using Godot;
using SodorSim.Core;
using Environment = Godot.Environment;

namespace Branchworks;

public partial class Main : Node3D
{
	readonly Camera3D camera = new() { Near = .09f, Far = 1650, Fov = 55 };
	readonly Dictionary<string, RollingView> fleet = [];
	readonly Label title = new(), stats = new(), thought = new(), hint = new();
	readonly CanvasLayer hud = new() { Layer = 2 };
	ModelLens lens = null!;
	Point passMark;
	double cadence, held, nextFocus;
	float freeDepth = 20;
	readonly FrameMeter meter = new();
	IWorldSource source = null!;
	Snapshot sim = null!;
	Railway data = null!;
	VehicleState Engine => sim.Vehicles.First(v => v.Id == targets[targetIndex]);
	readonly Label status = new();
	Scenery landscape = null!;
	Point origin, eye, free, tripod;
	Vector3 freeAngles;
	string[] targets = [];
	readonly Queue<string> recent = new();
	readonly Dictionary<string, double> travel = [];
	string? site;
	bool pinned;
	int targetIndex, duty = -1, shot = -1;
	double idle, elapsed, timeout, rate = 1;
	float speed = 14;
	bool automatic = true, saver, previousMode;
	int previousDuty, previousTarget;
	string? screenshot;
	string? portrait;
	int frames;
	static readonly string[] Shots = ["Three-quarter", "Chase", "Trackside", "Overhead", "Cab-side", "Lineside pan"];

	public override void _Ready()
	{
		string root = System.IO.Path.GetFullPath(ProjectSettings.GlobalizePath("res://") + "..");
		var args = OS.GetCmdlineUserArgs();
		int serverIndex = Array.IndexOf(args, "--server");
		string? server = serverIndex >= 0 && serverIndex + 1 < args.Length ? args[serverIndex + 1] :
			System.Environment.GetEnvironmentVariable("SODOR_SERVER");
		source = string.IsNullOrWhiteSpace(server) ? new EmbeddedWorldSource(new Railway(root)) : new RemoteWorldSource(root, server);
		timeout = ProjectSettings.GetSetting("pilot/idle_seconds", 60.0).AsDouble();
		var sky = new ProceduralSkyMaterial
		{
			SkyTopColor = new Color("5897bf"),
			SkyHorizonColor = new Color("f6e9cc"),
			GroundHorizonColor = new Color("eedebc"),
			GroundBottomColor = new Color("7a8550")
		};
		var world = new WorldEnvironment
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
		};
		AddChild(world);
		var key = new DirectionalLight3D
		{
			RotationDegrees = new(-38, 137, 0),
			LightColor = new Color("ffebce"),
			LightEnergy = .68f,
			ShadowEnabled = true,
			DirectionalShadowMaxDistance = 170
		};
		AddChild(key);
		AddChild(camera);
		camera.Current = true;
		lens = new(this, world, key, camera, args);
		AddChild(hud);
		hud.Visible = !args.Contains("--clean");
		camera.SetCullMaskValue(2, hud.Visible);
		Panel(28, 28, 615, 173);
		Text(title, 49, 43, 23, "f4cd80");
		Text(stats, 49, 83, 17, "fff5df");
		Panel(28, 748, 1010, 119);
		Text(thought, 49, 758, 19, "fff5df");
		Text(hint, 49, 827, 15, "b6d8c7");
		Panel(1250, 28, 322, 52);
		Text(status, 1270, 41, 17, "b6d8c7");
		int i = Array.IndexOf(args, "--screenshot");
		if (i >= 0 && i + 1 < args.Length) screenshot = args[i + 1];
		i = Array.IndexOf(args, "--portrait");
		if (screenshot != null && i >= 0 && i + 1 < args.Length) portrait = args[i + 1];
		i = Array.IndexOf(args, "--site");
		if (i >= 0 && i + 1 < args.Length) site = args[i + 1];
		i = Array.IndexOf(args, "--rate");
		if (i >= 0 && i + 1 < args.Length) rate = Math.Clamp(double.Parse(args[i + 1]), .25, 64);
	}
	void Initialize(Railway rail)
	{
		data = rail;
		landscape = new(this, data, lens.Classic);
		targets = data.Schedule.Districts.Select(d => d.Engine).ToArray();
		if (site != null)
		{
			var district = data.Schedule.Districts.FirstOrDefault(d => d.Stops.Contains(site) || d.Shed == site);
			if (district == null) site = null;
			else targetIndex = Array.IndexOf(targets,district.Engine);
		}
		foreach (var v in sim.Vehicles) fleet[v.Id] = new(this, data.Roster[v.Id], data.Assets.GetValueOrDefault(v.Id), lens.Classic);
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
	public override void _PhysicsProcess(double delta) => source.Advance(delta, rate);
	public override void _Input(InputEvent e)
	{
		if (targets.Length == 0) return;
		if (e is not (InputEventKey or InputEventMouse or InputEventJoypadButton or InputEventScreenTouch)) return;
		idle = 0;
		if (saver) { saver = false; automatic = previousMode; duty = previousDuty; targetIndex = previousTarget; shot = -1; return; }
		if (e is InputEventKey { Pressed: true, Echo: false } k)
		{
			switch (k.Keycode)
			{
				case Key.F1:
					if (automatic) { free = eye; freeAngles = camera.Rotation; }
					automatic = false; duty = -1; break;
				case Key.F2: automatic = true; site = null; pinned = false; duty = -1; elapsed = 0; shot = -1; break;
				case Key.F3:
					lens.Set(!lens.Classic);
					landscape.SetLook(lens.Classic);
					foreach (var view in fleet.Values) view.SetLook(lens.Classic);
					shot = -1; nextFocus = 0; break;
				case Key.Tab:
					targetIndex = (targetIndex + (k.ShiftPressed ? -1 : 1) + targets.Length) % targets.Length;
					automatic = true; site = null; pinned = true; duty = -1; shot = -1; break;
				case Key.J:
					var jobs = sim.Jobs.Where(j => j.Status == "assigned").ToArray();
					if (jobs.Length == 0) break;
					duty = (duty + 1) % jobs.Length;
					targetIndex = Array.IndexOf(targets,jobs[duty].Engine!);
					automatic = true; site = null; shot = -1; break;
				case Key.F11:
					var window = GetWindow();
					window.Mode = window.Mode == Window.ModeEnum.Fullscreen ? Window.ModeEnum.Windowed : Window.ModeEnum.Fullscreen;
					break;
				case Key.H:
					hud.Visible = !hud.Visible;
					camera.SetCullMaskValue(2, hud.Visible);
					break;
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
		int index = (int)(elapsed / 10) % Shots.Length;
		camera.Fov = lens.Classic ? 33 : 55;
		if (index != shot && portrait == null && (saver || (!pinned && duty < 0 && site == null && shot >= 0)))
		{
			int Interest(VehicleState v) =>
				(sim.Crossings.Any(c => c.Owner == v.Id) ? 8 : 0) +
				(sim.Events.Any(e => sim.SimTime - e.Tick * Simulation.Dt < 10 &&
					e.Kind is "race" or "departure" or "coupling" or "drop" && e.Text.Contains(v.Name)) ? 6 : 0) +
				(v.Duty?.Action is "refuel" or "couple" ? 4 : 0);
			var selected = sim.Vehicles.Where(v => v.Id == v.Consist && !recent.Contains(v.Id)).MaxBy(Interest)!;
			targetIndex = Array.IndexOf(targets,selected.Id);
			recent.Enqueue(selected.Id);
			if (recent.Count >= targets.Length) recent.Dequeue();
		}
		var p = Engine;
		var forward = new Point(Math.Cos(p.Heading), p.Grade, Math.Sin(p.Heading)) * p.Direction;
		var side = new Point(-Math.Sin(p.Heading), 0, Math.Cos(p.Heading));
		var up = new Point(0, 1, 0);
		var focus = p.Position + up * 1.85;
		if (portrait is "station" or "wide")
		{
			camera.Fov = 34;
			shot = portrait == "wide" ? 3 : 0;
			eye = focus + (shot == 3 ? new Point(32,10,-49) : new Point(16,.83,-15));
			return focus - new Point(shot == 3 ? 11 : 5,0,0);
		}
		if (site != null && !saver)
		{
			shot = index;
			var at = data.Route.Nodes.Single(n => n.Id == site).Position;
			bool quarry = site == "Quarry";
			if (lens.Classic && (quarry || site == "Harbour"))
			{
				eye = at + (quarry ? new Point(-21,6,-21) : new Point(-29,14,-34));
				return at + (quarry ? new Point(3,3.7,2) : new Point(4,3.8,6));
			}
			eye = at + (quarry ? new Point(-34,21,-34) : new Point(49,58,-82));
			return at + (quarry ? new Point(0,3,4) : new Point(36,0,-10));
		}
		if (index != shot || (tripod - focus).Length > 130)
		{
			shot = index;
			tripod = focus + forward * (p.Speed * 3 + 8) - side * (shot == 2 ? 14 : 32) + up * 2;
			if (lens.Classic)
			{
				passMark = focus + forward * (p.Speed * 4 + 3);
				tripod = passMark + forward * 10 - side * (shot == 2 ? 10 : 24) - up * .45;
			}
		}
		eye = shot switch
		{
			1 => focus - forward * 27 - side * 12 + up * 10,
			2 or 5 => tripod,
			3 => focus - side * 13 + up * 58,
			4 => focus - forward * 5 - side * 5 + up * 1.8,
			_ => focus + forward * 13 - side * 16 + up * 5
		};
		if (shot == 0 && targetIndex == 0)
		{
			eye = focus + forward * 9 - side * 24 + up * 7;
			focus -= forward * (p.Direction * 11);
		}
		if (lens.Classic)
		{
			double t = elapsed % 10;
			// Heading describes the body; reversing changes travel, not the chimney end.
			var nose = forward * p.Direction;
			focus = p.Position + up * 1.85;
			eye = shot switch
			{
				1 => focus - forward * (21 + t * .38) - side * 10 + up * 3.4,
				2 or 5 => tripod,
				3 => focus - side * 72 + forward * (47 - t) + up * 28,
				4 => focus - forward * (6 - t * .55) - side * 12 + up * .2,
				_ => focus + nose * (16 - t * .27) - side * 15 + up * .83
			};
			if (shot == 2) focus = Point.Mix(passMark, focus, .08);
			if (shot == 0) focus -= nose * (targetIndex == 0 ? 5 : 2);
		}
		if (duty >= 0 && !saver)
		{
			var next = Engine.Duty;
			if (next != null)
			{
				var goal = data.Route.Nodes.Single(n => n.Id == next.Target).Position;
				double gap = (goal - focus).Length;
				if (gap < 120) { eye = focus - side * (19 + gap * .62) + up * (9 + gap * .32); focus = Point.Mix(focus, goal, .45); }
				else if (elapsed % 10 > 7) { eye = goal - side * 32 + up * 14; focus = goal; }
			}
		}
		return focus;
	}
	public override void _Process(double delta)
	{
		status.Text = source.Status;
		if (source.State is not Snapshot state || source.Data is not Railway rail) return;
		idle += delta;
		if (!saver && timeout > 0 && idle >= timeout)
		{
			saver = true; previousMode = automatic; previousDuty = duty; previousTarget = targetIndex; automatic = true; shot = -1;
		}
		held += delta;
		bool sample = !automatic || !lens.Cadence || shot < 0 || (cadence += delta) >= .04;
		if (sample) sim = state;
		if (fleet.Count == 0) Initialize(rail);
		Point target = default;
		if (automatic && sample)
		{
			target = Film(held);
			cadence %= .04;
		}
		else if (!automatic) { Free(delta); camera.Fov = 55; }
		if (sample) held = 0;
		if ((eye - origin).Length > 2000) origin = eye;
		camera.Position = (eye - origin).Vec();
		if (automatic && sample)
		{
			camera.LookAt((target - origin).Vec(), Vector3.Up);
			var subjectPoint = Engine.Position + new Point(0, 1.85, 0);
			if (site != null && !saver || duty >= 0 || shot == 2 && (subjectPoint - target).Length > 15)
				subjectPoint = target;
			lens.Focus((subjectPoint - eye).Vec().Dot(-camera.Basis.Z));
		}
		landscape.Stream(eye, origin, sim.Granted, sim.Crossings);
		foreach (var v in sim.Vehicles)
		{
			fleet[v.Id].Update(v, origin, v.WheelTravel - travel.GetValueOrDefault(v.Id,v.WheelTravel));
			travel[v.Id] = v.WheelTravel;
		}
		if (!automatic && lens.Classic && (nextFocus -= delta) <= 0)
		{
			nextFocus = .1;
			var ray = -camera.Basis.Z;
			float depth = landscape.Trace(camera.Position, ray);
			foreach (var view in fleet.Values) depth = Math.Min(depth, view.Trace(camera.Position, ray));
			freeDepth = Mathf.Lerp(freeDepth, depth, .55f);
			lens.Focus(freeDepth);
		}
		if (meter.Done(lens.Name)) GetTree().Quit();
		var step = Engine.Duty;
		string mode = !automatic ? "FREE" : site != null && !saver ? site : duty >= 0 && !saver ? "Job" : Shots[shot];
		string clock = TimeSpan.FromHours(8).Add(TimeSpan.FromSeconds(sim.SimTime)).ToString(@"hh\:mm\:ss");
		var subject = targets[targetIndex];
		title.Text = $"{clock}    /    {data.Roster[subject].Name.ToUpperInvariant()}    ·    {mode}   {sim.TimeScale}×";
		string next = step == null ? "Changing jobs" : $"{step.Name}  ›  {step.Action}  ·  {step.Target}";
		string plant = Engine.Steam is SteamState steam
			? $"{steam.Pressure / 1000:F0} kPa    Tank {steam.Tank:F0} L    Coal {steam.Coal:F0} kg"
			: Engine.Kind == "road" ? "Road service" : "Yard traction";
		stats.Text = $"{Engine.Speed * 3.6:F1} km/h    {plant}\n{next}\nStopped {Engine.Idle:F1} s    Longest {Engine.MaxIdle:F1} s\n" +
			$"{sim.Jobs.Count(j => j.Status == "assigned")} assignments   /   {sim.Jobs.Count(j => j.Status == "open")} open jobs";
		thought.Text = Engine.Thought + "\n" + sim.Events.LastOrDefault(e => e.Kind != "thought")?.Text;
		hint.Text = saver ? $"SCREENSAVER    /    {lens.Name}    /    Any input to return" :
			$"F1  Free     F2  Cine     F3  {lens.Name}     TAB  Vehicle     J  Duty     " + (source is EmbeddedWorldSource ? "+ / −  Time     " : "") + "H  Instruments     F11  Fullscreen";
		if (++frames == 150 && screenshot != null)
		{
			var image = GetViewport().GetTexture().GetImage();
			GD.Print($"Screenshot: {image.SavePng(screenshot)}");
			GetTree().Quit();
		}
	}
	public override void _ExitTree()
	{
		if (sim != null) GD.Print($"Service: {sim.SimTime:F1}s, stops {sim.Stops}, conflicts {sim.Conflicts}");
		source?.Dispose();
	}
}
