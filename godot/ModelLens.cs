using Godot;
using Environment = Godot.Environment;

namespace Branchworks;

sealed class ModelLens
{
    const string Settings = "user://viewer.cfg";
    readonly ConfigFile config = new();
    readonly WorldEnvironment world;
    readonly DirectionalLight3D key;
    readonly Camera3D camera;
    readonly Environment plain, classic;
    readonly CameraAttributesPractical lens = new();
    readonly CanvasLayer print = new() { Layer = 1 };
    ShaderMaterial? film;
    public void Sample(double seconds) => film?.SetShaderParameter("episode_time",(float)seconds);
    readonly float strength = ProjectSettings.GetSetting("pilot/blur_strength", .42f).AsSingle();
    readonly bool forward;
    public bool Classic { get; private set; }
    public string Name => Classic ? "Classic" : "Plain";
    public bool Cadence => Classic && cadence;
    readonly bool cadence;

    public ModelLens(Node parent, WorldEnvironment world, DirectionalLight3D key, Camera3D camera, string[] args)
    {
        this.world = world;
        this.camera = camera;
        this.key = key;
        plain = world.Environment;
        classic = (Environment)plain.Duplicate();
        string renderer = RenderingServer.GetCurrentRenderingMethod();
        bool desktop = DisplayServer.GetName() != "headless";
        forward = desktop && renderer == "forward_plus";
        GD.Print($"Renderer: {renderer} / {RenderingServer.GetCurrentRenderingDriverName()}, studio effects: {forward}");
        cadence = args.Contains("--cadence") || ProjectSettings.GetSetting("pilot/cadence_25", false).AsBool();
        parent.AddChild(print);
        if (desktop)
        {
            film = new ShaderMaterial { Shader = GD.Load<Shader>("res://print.gdshader") };
            film.SetShaderParameter("safe_frame", args.Contains("--safe-frame") || ProjectSettings.GetSetting("pilot/safe_frame", false).AsBool());
            var rect = new ColorRect { Material = film, MouseFilter = Control.MouseFilterEnum.Ignore };
            print.AddChild(rect);
            rect.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            classic.Sky = new Sky { SkyMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://backcloth.gdshader") } };
            classic.ReflectedLightSource = Environment.ReflectionSource.Sky;
            classic.AmbientLightColor = new("d1e6ff");
            classic.AmbientLightEnergy = .54f;
            classic.FogDensity = .00175f;
            classic.FogSkyAffect = .08f;
            classic.FogLightColor = new("c2cdb9");
            classic.TonemapMode = Environment.ToneMapper.Filmic;
            classic.TonemapExposure = .98f;
            classic.AdjustmentContrast = 1.12f;
            classic.TonemapWhite = 3.4f;
            classic.AdjustmentEnabled = true;
            classic.AdjustmentSaturation = 1.16f;
            classic.AdjustmentColorCorrection = new GradientTexture1D
            {
                Width = 256,
                Gradient = new Gradient
                {
                    Offsets = [0, .18f, .48f, .78f, 1],
                    Colors = [new("0a0b11"), new("282829"), new("837c72"), new("d7cbb8"), new("fff7e9")]
                }
            };
            if (forward)
            {
                classic.SsaoEnabled = true;
                classic.SsaoRadius = .75f;
                classic.SsaoIntensity = 2.1f;
                classic.SsaoLightAffect = .26f;
                classic.GlowEnabled = true;
                classic.GlowBlendMode = Environment.GlowBlendModeEnum.Screen;
                classic.GlowIntensity = .18f;
                classic.GlowHdrThreshold = .92f;
                classic.GlowBloom = .065f;
            }
        }
        config.Load(Settings);
        int i = Array.IndexOf(args, "--look");
        string value = i >= 0 && i+1 < args.Length ? args[i+1].ToLowerInvariant() : "";
        Set(value is "classic" or "plain" ? value == "classic" : config.GetValue("video", "classic", true).AsBool(),
            value is "classic" or "plain");
    }

    public void Set(bool on, bool save = true)
    {
        Classic = on;
        world.Environment = on ? classic : plain;
        camera.Attributes = on && forward ? lens : null;
        print.Visible = on;
        key.RotationDegrees = on ? new(-43, 146, 0) : new(-38, 137, 0);
        key.LightColor = new(on ? "ffe3bc" : "ffebce");
        key.LightEnergy = on ? 1.63f : .68f;
        key.DirectionalShadowMaxDistance = on ? 106 : 170;
        key.DirectionalShadowSplit1 = on ? .12f : .1f;
        key.DirectionalShadowSplit2 = on ? .29f : .2f;
        key.DirectionalShadowSplit3 = on ? .55f : .5f;
        key.DirectionalShadowBlendSplits = on;
        GD.Print($"Look: {Name}");
        if (!save) return;
        config.SetValue("video", "classic", on);
        if (config.Save(Settings) != Error.Ok) GD.PushWarning("Could not save viewer look");
    }

    public void Focus(float depth) => Focus(camera, lens, depth);
    public void Focus(Camera3D camera, CameraAttributesPractical lens, float depth)
    {
        camera.Attributes = Classic && forward ? lens : null;
        if (!Classic || !forward) return;
        // Thin lens, distances in miniature metres. Expand the acceptable
        // circle-of-confusion interval back into full-size render units.
        float s = Mathf.Clamp(depth, 1.6f, 240) / 32;
        float f = .012f / Mathf.Tan(Mathf.DegToRad(camera.Fov * .5f));
        float hyperfocal = f*f / (4 * .00003f) + f;
        float spread = Mathf.Clamp((s-f) / hyperfocal, .085f, .32f);
        lens.DofBlurNearEnabled = lens.DofBlurFarEnabled = strength > 0;
        lens.DofBlurNearDistance = 32*s / (1+spread);
        lens.DofBlurFarDistance = 32*s / (1-spread);
        lens.DofBlurNearTransition = 14*s;
        lens.DofBlurFarTransition = 47*s;
        lens.DofBlurAmount = Mathf.Clamp(strength, 0, 1);
    }
}
