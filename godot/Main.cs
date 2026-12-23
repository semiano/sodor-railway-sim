using Godot;
using SodorSim.Core;
using Environment = Godot.Environment;

namespace Branchworks;

public partial class Main : Node3D
{
	readonly Camera3D camera = new() { Near = .09f, Far = 1650, Fov = 55 };
	readonly Dictionary<string, RollingView> fleet = [];
	readonly Label title = new(), stats = new(), thought = new(), hint = new();
	readonly CanvasLayer hud = new();
	Simulation sim = null!;
	Scenery landscape = null!;
	Point origin, eye, free, tripod;
	Vector3 freeAngles;
	string[] duties = [];
	string[] targets = [];
	string passengerNames = "";
	int targetIndex, duty = -1, shot = -1;
	double idle, elapsed, timeout, previousTravel, rate = 1;
	float speed = 14;
	bool automatic = true, saver, previousMode;
	int previousDuty;
	string? screenshot;
	int frames;
	static readonly string[] Shots = ["Three-quarter", "Chase", "Trackside", "Overhead", "Cab-side", "Lineside pan"];

	public override void _Ready()
	{
		string root = System.IO.Path.GetFullPath(ProjectSettings.GlobalizePath("res://") + "..");
		var data = new Railway(root);
		sim = new(data);
		landscape = new(this, data);
		duties = data.Schedule.Steps.Select(s => s.Duty).Distinct().ToArray();
		targets = [data.Schedule.Engine, .. data.Schedule.Coaches];
		passengerNames = string.Join("  ·  ", targets.Select(id => data.Roster[id].Name));
		timeout = ProjectSettings.GetSetting("pilot/idle_seconds", 60.0).AsDouble();
		foreach (var v in sim.Vehicles) fleet[v.Stock.Id] = new(this, v.Stock, data.Assets.GetValueOrDefault(v.Stock.Id));
		var sky = new ProceduralSkyMaterial
		{
			SkyTopColor = new Color("5897bf"),
			SkyHorizonColor = new Color("f6e9cc"),
			GroundHorizonColor = new Color("eedebc"),
			GroundBottomColor = new Color("7a8550")
		};
		AddChild(new WorldEnvironment
		{
			Environment = new Environment
			{
				BackgroundMode = Environment.BGMode.Sky,
				Sky = new Sky { SkyMaterial = sky },
				AmbientLightSource = Environment.AmbientSource.Color,
				AmbientLightColor = new Color("d3e2ff"),
				AmbientLightEnergy = .42f,
				FogEnabled = true,
				FogDensity = .0011f,
				FogLightColor = new Color("b2c7d1")
			}
		});
		AddChild(new DirectionalLight3D
		{
			RotationDegrees = new(-38, 137, 0),
			LightColor = new Color("ffebce"),
			LightEnergy = .68f,
			ShadowEnabled = true,
			DirectionalShadowMaxDistance = 170
		});
		AddChild(camera);
		camera.Current = true;
		AddChild(hud);
		Panel(28, 28, 615, 173);
		Text(title, 49, 43, 23, "f4cd80");
		Text(stats, 49, 83, 17, "fff5df");
		Panel(28, 748, 920, 119);
		Text(thought, 49, 758, 19, "fff5df");
		Text(hint, 49, 827, 15, "b6d8c7");
		var args = OS.GetCmdlineUserArgs();
		int i = Array.IndexOf(args, "--screenshot");
		if (i >= 0 && i + 1 < args.Length) screenshot = args[i + 1];
		i = Array.IndexOf(args, "--rate");
		if (i >= 0 && i + 1 < args.Length) rate = Math.Clamp(double.Parse(args[i + 1]), .25, 64);
		GD.Print($"Branchworks ready: {fleet.Count} vehicles, {data.Route.Nodes.Count(n => n.Station)} stations, {data.Route.Gauge.Metres:F3} m gauge");
	}
	void Panel(int x, int y, int w, int h)
	{
		hud.AddChild(new ColorRect { Position = new(x, y), Size = new(w, h), Color = new Color("11282ee4"), MouseFilter = Control.MouseFilterEnum.Ignore });
		hud.AddChild(new ColorRect { Position = new(x, y), Size = new(4, h), Color = new Color("d8a657"), MouseFilter = Control.MouseFilterEnum.Ignore });
	}
	void Text(Label label, int x, int y, int size, string color)
	{
		label.Position = new(x, y);
		label.AddThemeFontSizeOverride("font_size", size);
		label.AddThemeColorOverride("font_color", new Color(color));
		hud.AddChild(label);
	}
	public override void _PhysicsProcess(double delta) => sim.Advance(delta, rate);
	public override void _Input(InputEvent e)
	{
		if (e is not (InputEventKey or InputEventMouse or InputEventJoypadButton or InputEventScreenTouch)) return;
		idle = 0;
		if (saver) { saver = false; automatic = previousMode; duty = previousDuty; shot = -1; return; }
		if (e is InputEventKey { Pressed: true, Echo: false } k)
		{
			switch (k.Keycode)
			{
				case Key.F1:
					if (automatic) { free = eye; freeAngles = camera.Rotation; }
					automatic = false; duty = -1; break;
				case Key.F2: automatic = true; duty = -1; elapsed = 0; shot = -1; break;
				case Key.Tab:
					targetIndex = (targetIndex + (k.ShiftPressed ? -1 : 1) + targets.Length) % targets.Length;
					automatic = true; duty = -1; shot = -1; break;
				case Key.J: duty = (duty + 1) % duties.Length; automatic = true; shot = -1; break;
				case Key.F11:
					var window = GetWindow();
					window.Mode = window.Mode == Window.ModeEnum.Fullscreen ? Window.ModeEnum.Windowed : Window.ModeEnum.Fullscreen;
					break;
				case Key.H: hud.Visible = !hud.Visible; break;
				case Key.Equal: case Key.Plus: case Key.KpAdd: rate = Math.Min(64, rate * 2); break;
				case Key.Minus: case Key.KpSubtract: rate = Math.Max(.25, rate / 2); break;
			}
		}
		if (automatic) return;
		if (e is InputEventMouseMotion motion && Input.IsMouseButtonPressed(MouseButton.Right))
		{
			freeAngles.Y -= motion.Relative.X * .003f;
			freeAngles.X = Math.Clamp(freeAngles.X - motion.Relative.Y * .003f, -1.54f, 1.54f);
		}
		if (e is InputEventMouseButton { Pressed: true } button)
			speed = Math.Clamp(speed * (button.ButtonIndex == MouseButton.WheelUp ? 1.3f :
				button.ButtonIndex == MouseButton.WheelDown ? 1 / 1.3f : 1), .5f, 500);
	}
	void Free(double dt)
	{
		int Down(Key k) => Input.IsKeyPressed(k) ? 1 : 0;
		camera.Rotation = freeAngles;
		var move = camera.Basis.X * (Down(Key.D) - Down(Key.A)) + camera.Basis.Z * (Down(Key.S) - Down(Key.W))
			+ Vector3.Up * (Down(Key.E) - Down(Key.Q));
		if (move.LengthSquared() > 0) idle = 0;
		free += (move.Normalized() * speed * (float)dt * (Down(Key.Shift) > 0 ? 6 : Down(Key.Ctrl) > 0 ? .2f : 1)).World();
		eye = free;
	}
	Point Film(double dt)
	{
		elapsed += dt;
		var vehicle = sim.Vehicles.First(v => v.Stock.Id == (duty >= 0 ? sim.Data.Schedule.Engine : targets[targetIndex]));
		var p = vehicle.Pose;
		var forward = new Point(Math.Cos(p.Yaw), p.Grade, Math.Sin(p.Yaw)) * sim.Direction;
		var side = new Point(-Math.Sin(p.Yaw), 0, Math.Cos(p.Yaw));
		var up = new Point(0, 1, 0);
		var focus = p.Position + up * 1.85;
		int index = (int)(elapsed / 10) % Shots.Length;
		if (index != shot || (tripod - focus).Length > 130)
		{
			shot = index;
			tripod = focus + forward * (sim.Train.Speed * 3 + 8) - side * (shot == 2 ? 14 : 32) + up * 2;
		}
		eye = shot switch
		{
			1 => focus - forward * 27 - side * 12 + up * 10,
			2 or 5 => tripod,
			3 => focus - side * 13 + up * 58,
			4 => focus - forward * 5 - side * 5 + up * 1.8,
			_ => focus + forward * 13 - side * 16 + up * 5
		};
		if (shot == 0 && targetIndex == 0 && sim.Train.Vehicles.Any(v => v.Kind == "coach"))
		{
			eye = focus + forward * 9 - side * 24 + up * 7;
			focus -= forward * 11;
		}
		if (duty >= 0)
		{
			var next = sim.Data.Schedule.Steps.Skip(sim.Agent.Index).FirstOrDefault(s => s.Duty == duties[duty]);
			if (next != null)
			{
				var goal = sim.Data.Route.Nodes.Single(n => n.Id == next.Target).Position;
				double gap = (goal - focus).Length;
				if (gap < 120) { eye = focus - side * (19 + gap * .62) + up * (9 + gap * .32); focus = Point.Mix(focus, goal, .45); }
				else if (elapsed % 10 > 7) { eye = goal - side * 32 + up * 14; focus = goal; }
			}
		}
		return focus;
	}
	public override void _Process(double delta)
	{
		idle += delta;
		if (!saver && timeout > 0 && idle >= timeout)
		{
			saver = true; previousMode = automatic; previousDuty = duty; automatic = true; shot = -1;
		}
		Point target = default;
		if (automatic) target = Film(delta); else Free(delta);
		if ((eye - origin).Length > 2000) origin = eye;
		camera.Position = (eye - origin).Vec();
		if (automatic) camera.LookAt((target - origin).Vec(), Vector3.Up);
		landscape.Stream(eye, origin, sim.Dispatcher, sim.Data.Schedule.Engine);
		foreach (var v in sim.Vehicles)
			fleet[v.Stock.Id].Update(v, origin, sim.WheelTravel - previousTravel, sim.Steam.Exhaust);
		previousTravel = sim.WheelTravel;
		var step = sim.Current;
		string mode = !automatic ? "FREE" : duty >= 0 ? duties[duty] : Shots[shot];
		string clock = TimeSpan.FromHours(8).Add(TimeSpan.FromSeconds(sim.Time)).ToString(@"hh\:mm\:ss");
		var subject = automatic && duty < 0 ? targets[targetIndex] : sim.Data.Schedule.Engine;
		title.Text = $"{clock}    /    {sim.Data.Roster[subject].Name.ToUpperInvariant()}    ·    {mode}   {rate}×";
		string next = step == null ? "Stabled" : $"{step.Duty}  ›  {step.Action}  ·  {step.Target}";
		if (step?.Action == "stop") next += $"   {Math.Max(0, sim.Time - step.Due):0}s late";
		stats.Text = $"{sim.Train.Speed * 3.6:F1} km/h    {sim.Steam.Pressure / 1000:F0} kPa    Water {sim.Steam.Water:F0} L    Fire {sim.Steam.Fire:P0}\n" +
			$"Regulator {sim.Crew.Regulator:P0}    Cutoff {sim.Crew.Cutoff:P0}    Crew: {sim.Agent.Mood}\n{next}\nMorning local: {passengerNames}";
		thought.Text = sim.Agent.Thought + (sim.Train.Vehicles.Any(v => v.Kind == "coach") ? "\n" + sim.Agent.LastMessage : "");
		hint.Text = saver ? "SCREENSAVER    /    Any input to return" :
			"F1  Free     F2  Cine     TAB  Vehicle     J  Duty     + / −  Time     H  Instruments     F11  Fullscreen";
		if (++frames == 150 && screenshot != null)
		{
			var image = GetViewport().GetTexture().GetImage();
			GD.Print($"Screenshot: {image.SavePng(screenshot)}");
			GetTree().Quit();
		}
	}
	public override void _ExitTree() => GD.Print($"Service: {sim.Time:F1}s, stops {sim.Stops.Count}, conflicts {sim.Dispatcher.Conflicts}");
}
