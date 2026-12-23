using Godot;
using SodorSim.Core;

namespace Branchworks;

sealed class Plume(Node3D parent, Vector3 chimney)
{
    sealed class Puff
    {
        public required Sprite3D Sprite;
        public Point Position;
        public float Age, Speed, Drift;
    }

    readonly List<Puff> pool = [];
    readonly Random random = new(1984);
    Texture2D? cloud;
    int cursor;
    double phase, idle;

    static Texture2D Cloud()
    {
        using var img = Image.CreateEmpty(96,96,false,Image.Format.Rgba8);
        using var noise = new FastNoiseLite { Frequency = .062f };
        for (int y=0; y<96; y++)
            for (int x=0; x<96; x++)
            {
                float r = new Vector2(x-48,y-48).Length()/48;
                float n = noise.GetNoise2D(x,y);
                float a = 1-Mathf.SmoothStep(.08f,1,r+n*.29f);
                img.SetPixel(x,y,new(1,1,1,a*(.78f+n*.21f)));
            }
        img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }

    public void Reset()
    {
        foreach (var puff in pool) puff.Sprite.Visible = false;
        phase = idle = 0;
    }

    public void Update(Node3D root, Point origin, float exhaust, double angle, bool paused)
    {
        float dt = paused ? 0 : (float)parent.GetProcessDeltaTime();
        phase += angle;
        idle += dt;
        if (exhaust > .001f && (phase >= Math.PI/2 || idle > .42))
        {
            phase %= Math.PI/2;
            idle = 0;
            if (pool.Count < 48)
            {
                var sprite = new Sprite3D
                {
                    Texture = cloud ??= Cloud(), PixelSize = .01f, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                };
                parent.AddChild(sprite);
                pool.Add(new Puff { Sprite = sprite });
            }
            var puff = pool[cursor];
            cursor = (cursor+1)%48;
            puff.Age = 0;
            puff.Drift = random.NextSingle()-.5f;
            puff.Speed = 1.2f + Math.Min(exhaust,2) + random.NextSingle()*.64f;
            puff.Position = origin + root.ToGlobal(chimney).World();
            puff.Sprite.Visible = true;
            puff.Sprite.Modulate = new Color(cursor%3 == 0 ? "989692" : "fffdf5");
        }
        foreach (var p in pool)
        {
            if (!p.Sprite.Visible) continue;
            float t = p.Age += dt;
            if (t > 4.5f) { p.Sprite.Visible = false; continue; }
            p.Position += new Point(-.74+p.Drift,p.Speed/(1+t*.49f),p.Drift*.74) * dt;
            p.Sprite.Position = (p.Position-origin).Vec();
            p.Sprite.Scale = Vector3.One * (.86f+t*1.53f);
            p.Sprite.Modulate = new Color(p.Sprite.Modulate, .82f*Mathf.Pow(1-t/4.5f,2));
        }
    }
}
