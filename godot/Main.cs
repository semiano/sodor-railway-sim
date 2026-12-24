using Godot;
using SodorSim.Core;
using Environment = Godot.Environment;

namespace Branchworks;

public partial class Main : Node3D
{
	public string? LiveServer { get; set; }
	public Action? Leave { get; set; }
	readonly Camera3D camera = new() { Near = .09f, Far = 1650, Fov = 55 };
	readonly Dictionary<string, RollingView> fleet = [];
	readonly CanvasLayer hud = new() { Layer = 2 };
	readonly Graphics graphics = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
	readonly Control menu = new() { Visible=false };
	readonly Button pauseButton = new() { Position=new(19,857), Size=new(145,38) };
	readonly Button pauseSettings = new() { CustomMinimumSize=new(494,41) };
	readonly Label notice = new() { Position=new(500,830), Size=new(600,32), HorizontalAlignment=HorizontalAlignment.Center };
	Task<bool>? pauseRequest;
	double noticeTime;
	readonly ColorRect fade = new() { Color=new Color("142c2e"), Size=new(1600,900), MouseFilter=Control.MouseFilterEnum.Ignore, Visible=false };
	StudioView[] feeds = [];
	Soundstage audio = null!;
	bool commentary=true, captions=true;
	string? layoutLock, recording, waitForAiLayout;
	int matchingFrames;
	long lastPlan=-1;
	string layout="single";
	int remoteShot;
	bool OnAir => automatic && !pinned && site==null && duty<0 && portrait==null;
	VehicleState[] subjects=[];
	ModelLens lens = null!;
	Point passMark;
	double cadence, held, nextFocus;
	float freeDepth = 20;
	readonly FrameMeter meter = new();
	IWorldSource source = null!;
	Snapshot sim = null!;
	Railway data = null!;
	VehicleState Engine => sim.Vehicles.First(v => v.Id == targets[targetIndex]);
	Scenery landscape = null!;
	Point origin, eye, free, tripod;
	Vector3 freeAngles;
	string[] targets = [];
	readonly Dictionary<string, double> travel = [];
	string? site;
	bool pinned;
	int targetIndex, duty = -1, shot = -1;
	double idle, elapsed, timeout, rate = 1;
	float speed = 14;
	bool automatic = true, saver, previousMode;
	int previousDuty, previousTarget;
	string? screenshot;
#if DEBUG
	string? pauseCapture;
	ulong frozenAt;
	double frozenTime;
	bool testedPause, testedResume;
#endif
	string? portrait;
	int frames, captionFrames;
	static readonly string[] Shots = Director.Shots;

	public override void _Ready()
	{
		string root = System.IO.Path.GetFullPath(ProjectSettings.GlobalizePath("res://") + "..");
		var args = OS.GetCmdlineUserArgs();
		int serverIndex = Array.IndexOf(args, "--server");
		string? server = serverIndex >= 0 && serverIndex + 1 < args.Length ? args[serverIndex + 1] :
			System.Environment.GetEnvironmentVariable("SODOR_SERVER");
		server = LiveServer ?? server;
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
		camera.SetCullMaskValue(2, false);
		hud.AddChild(fade);
		hud.AddChild(graphics);
		hud.AddChild(menu);
		string? Option(string flag) => Array.IndexOf(args,flag) is int n && n>=0 && n+1<args.Length ? args[n+1] : null;
		layoutLock=Option("--layout");
#if DEBUG
		pauseCapture=Option("--test-pause");
#endif
		waitForAiLayout=Option("--wait-ai-layout") switch { "split2" => "split", var name => name };
		recording=Option("--record");
		menu.Visible=args.Contains("--settings");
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
		audio = new(this,rail,recording);
		feeds = Enumerable.Range(0,4).Select(_=>new StudioView(this)).ToArray();
		Settings();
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
	void Settings()
	{
		menu.AddChild(new ColorRect { Size=new(1600,900),Color=new("09191b91") });
		menu.AddChild(new ColorRect { Position=new(509,76),Size=new(582,746),Color=new("102f31fc") });
		menu.AddChild(new ColorRect { Position=new(509,76),Size=new(582,5),Color=new("ecc078") });
		var box=new VBoxContainer { Position=new(553,105),Size=new(494,685) };
		menu.AddChild(box);
		box.AddThemeConstantOverride("separation",10);
		Label Label(string value,int size)
		{
			var l=new Label { Text=value,CustomMinimumSize=new(142,36) };
			l.AddThemeFontSizeOverride("font_size",size);
			l.AddThemeColorOverride("font_color",new("ffe2a8"));
			return l;
		}
		box.AddChild(Label("Broadcast settings",32));
		hud.AddChild(pauseButton);
		hud.MoveChild(pauseButton,menu.GetIndex());
		hud.AddChild(notice);
		notice.AddThemeColorOverride("font_color",new("ffe2a8"));
		notice.AddThemeStyleboxOverride("normal",new StyleBoxFlat { BgColor=new("102f31") });
		notice.Visible=false;
		box.AddChild(pauseSettings);
		foreach (var button in new[]{pauseButton,pauseSettings})
		{
			button.FocusMode=Control.FocusModeEnum.None;
			button.AddThemeFontSizeOverride("font_size",18);
			button.AddThemeColorOverride("font_color",new("ffe2a8"));
			button.AddThemeStyleboxOverride("normal",new StyleBoxFlat { BgColor=new("24494a") });
			button.Pressed+=TogglePause;
		}
		for(int i=0;i<Soundstage.Buses.Length;i++)
		{
			int bus=i;
			var row=new HBoxContainer();
			box.AddChild(row);
			row.AddChild(Label(Soundstage.Buses[i],20));
			var slider=new HSlider { Value=audio.Volume(bus),CustomMinimumSize=new(267,36),Step=1 };
			var amount=Label($"{slider.Value}%",18);
			amount.CustomMinimumSize=new(66,36);
			amount.HorizontalAlignment=HorizontalAlignment.Right;
			row.AddChild(slider); row.AddChild(amount);
			slider.ValueChanged+=v=>{audio.Volume(bus,(float)v); amount.Text=$"{v}%";};
		}
		void Toggle(string label,Func<string> value,Action change)
		{
			var button=new Button { CustomMinimumSize=new(494,41),FocusMode=Control.FocusModeEnum.None };
			button.AddThemeFontSizeOverride("font_size",18);
			button.AddThemeStyleboxOverride("normal",new StyleBoxFlat { BgColor=new("24494a") });
			void Refresh()=>button.Text=$"{label}     /     {value()}";
			button.Pressed+=()=>{change();Refresh();};
			menu.VisibilityChanged+=Refresh;
			Refresh();
			box.AddChild(button);
		}
		Toggle("Mute",()=>audio.Muted?"On":"Off",audio.Mute);
		Toggle("Picture",()=>lens.Name,ChangeLook);
		Toggle("Commentary",()=>commentary?"On":"Off",()=>commentary=!commentary);
		Toggle("Captions",()=>captions?"On":"Off",()=>captions=!captions);
		Toggle("Camera",()=>OnAir?"Broadcast":"Free",()=>{if(OnAir) Fly();else Rejoin();});
		Toggle("Layout",()=>layoutLock??"Director",()=>layoutLock=layoutLock switch {null=>"single","single"=>"pip","pip"=>"split","split"=>"quad",_=>null});
		var leave = new Button { Text="Return to Episode Studio" };
		leave.Pressed += () => Leave?.Invoke();
		box.AddChild(leave);
	}
	void TogglePause()
	{
		if (pauseRequest==null && source.State is Snapshot state)
			pauseRequest=source.SetPaused(!state.Paused);
	}
	void UpdatePause(double delta)
	{
		if (pauseRequest is { IsCompleted:true })
		{
			if (!pauseRequest.IsCompletedSuccessfully || !pauseRequest.Result)
			{
				notice.Text="Pause control unavailable — check server access";
				noticeTime=4;
			}
			pauseRequest=null;
		}
		notice.Visible=(noticeTime-=delta)>0;
		pauseButton.Disabled=pauseSettings.Disabled=pauseRequest!=null;
		string action=sim.Paused?"Resume":"Pause";
		pauseButton.Text=$"{action}   [P]";
		pauseSettings.Text=$"{action} railway   /   P";
	}
	void Fly()
	{
		if (automatic) { free=eye; freeAngles=camera.Rotation; }
		automatic=false; duty=-1;
	}
	void Rejoin()
	{
		automatic=true; site=null; pinned=false; duty=-1; elapsed=0; shot=-1; lastPlan=-1;
	}
	void ChangeLook()
	{
		lens.Set(!lens.Classic);
		landscape.SetLook(lens.Classic);
		foreach (var view in fleet.Values) view.SetLook(lens.Classic);
		shot=-1; nextFocus=0;
	}
	public override void _PhysicsProcess(double delta) => source.Advance(delta, rate);
	public override void _Input(InputEvent e)
	{
		if (targets.Length == 0) return;
		if (e is not (InputEventKey or InputEventMouse or InputEventJoypadButton or InputEventScreenTouch)) return;
		idle = 0;
		if (e is InputEventKey { Pressed:true, Echo:false, Keycode:Key.P }) { TogglePause(); return; }
		if (saver) { saver = false; automatic = previousMode; duty = previousDuty; targetIndex = previousTarget; shot = -1; lastPlan=-1; return; }
		if (e is InputEventKey { Pressed: true, Echo: false } k)
		{
			if (k.Keycode==Key.Escape) { menu.Visible=!menu.Visible; graphics.Help=false; return; }
			if (menu.Visible) return;
			switch (k.Keycode)
			{
				case Key.F1: Fly(); graphics.Help=!graphics.Help; break;
				case Key.Question: case Key.Slash: graphics.Help=!graphics.Help; break;
				case Key.F2: Rejoin(); graphics.Help=false; break;
				case Key.F3: ChangeLook(); break;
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
					graphics.Details=!graphics.Details;
					break;
				case Key.Equal: case Key.Plus: case Key.KpAdd: rate = Math.Min(64, rate * 2); break;
				case Key.Minus: case Key.KpSubtract: rate = Math.Max(.25, rate / 2); break;
			}
		}
		if (automatic || menu.Visible) return;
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
		int index = OnAir ? remoteShot : (int)(elapsed / 10) % Shots.Length;
		camera.Fov = lens.Classic ? 33 : 55;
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
			double t = OnAir ? Math.Min(10,elapsed) : elapsed % 10;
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
			if (shot == 2 && (passMark-focus).Length<8) focus = Point.Mix(passMark, focus, .6);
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
		if (source.State is not Snapshot state || source.Data is not Railway rail) return;
		if (!state.Paused) idle += delta;
		if (!OnAir && !menu.Visible && !saver && timeout > 0 && idle >= timeout)
		{
			saver = true; previousMode = automatic; previousDuty = duty; previousTarget = targetIndex; automatic = true; shot = -1;
		}
		if (!state.Paused) held += delta;
		bool sample = !automatic || !lens.Cadence || shot < 0 || (cadence += delta) >= .04;
		if (sample) sim = state;
		if (fleet.Count == 0) Initialize(rail);
		UpdatePause(delta);
		source.Watching=OnAir;
		camera.SetCullMaskValue(2,hud.Visible && !OnAir);
		var plan=OnAir || saver ? source.Plan : null;
		if (plan==null) lastPlan=-1;
		if (plan!=null && lastPlan!=plan.Sequence)
		{
			lastPlan=plan.Sequence;
			targetIndex=Array.IndexOf(targets,plan.Slots[0].Target);
			remoteShot=Math.Max(0,Array.IndexOf(Shots,plan.Slots[0].Shot));
			shot=-1; elapsed=0; sample=true;
		}
		string nextLayout=OnAir ? layoutLock ?? plan?.Layout ?? "single" : "single";
		if (layout!=nextLayout)
		{
			layout=nextLayout;
			fade.Visible=true; fade.Modulate=Colors.White;
			CreateTween().TweenProperty(fade,"modulate:a",0f,.48).SetTrans(Tween.TransitionType.Sine);
		}
		graphics.Layout=layout;
		var rects=graphics.Rectangles;
		var ids=plan?.Slots.Select(s=>s.Target) ?? new[]{Engine.Id};
		subjects=ids.Concat(targets).Distinct().Take(rects.Length).Select(id=>sim.Vehicles.First(v=>v.Id==id)).ToArray();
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
		for(int i=0;i<feeds.Length;i++)
		{
			if(i>=subjects.Length || i==0 && layout is "single" or "pip") feeds[i].Hide();
			else feeds[i].Show(rects[i],origin,subjects[i],plan?.Slots.ElementAtOrDefault(i)?.Shot??Shots[0],lens,i==0?camera:null);
		}
		landscape.Stream(subjects.Skip(1).Select(v=>v.Position).Prepend(eye), origin, sim.Granted, sim.Crossings);
		audio.Update(sim,origin,eye,delta,source,commentary);
		foreach (var v in sim.Vehicles)
		{
			fleet[v.Id].Update(v, origin, v.WheelTravel - travel.GetValueOrDefault(v.Id,v.WheelTravel),sim.Paused);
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
		graphics.Frame=sim; graphics.Subjects=subjects;
		graphics.Status=!automatic?"FREE":!OnAir?"FOLLOW":source is EmbeddedWorldSource?"LOCAL":plan==null?"LINKING":"LIVE";
		graphics.Line=captions ? audio.Speaking : null;
		var marker=(Engine.Position-origin).Vec()+Vector3.Up*(float)(data.Roster[Engine.Id].Height+.6);
		graphics.Plate=camera.IsPositionBehind(marker)?null:camera.UnprojectPosition(marker);
		graphics.QueueRedraw();
#if DEBUG
		if (pauseCapture!=null) TestPause();
#endif
		captionFrames=graphics.Line==null ? 0 : captionFrames+1;
		matchingFrames = plan?.Source=="ai" && plan.Layout==waitForAiLayout && layoutLock==null ? matchingFrames+1 : 0;
		if (++frames >= 150 && screenshot != null && (waitForAiLayout==null || matchingFrames>=45)
			&& (!OS.GetCmdlineUserArgs().Contains("--wait-line") || captionFrames>=10))
		{
			if (waitForAiLayout!=null) GD.Print($"Live AI plan #{plan!.Sequence}: {plan.Layout}");
			var image = GetViewport().GetTexture().GetImage();
			GD.Print($"Screenshot: {image.SavePng(screenshot)}");
			GetTree().Quit();
		}
#if DEBUG
		// Exercise the real shortcut, not a separate test-only control path.
		void TestPause()
		{
			void Press()
			{
				Input.ParseInputEvent(new InputEventKey { Keycode=Key.P, Pressed=true });
				Input.ParseInputEvent(new InputEventKey { Keycode=Key.P, Pressed=false });
			}
			if (Time.GetTicksMsec()>90000 || notice.Visible)
			{
				GD.PushError("Pause test: timeout or refused control");
				GetTree().Quit(1);
				return;
			}
			if (!testedPause && frames>=150)
			{
				testedPause=true;
				Press();
			}
			if (!testedPause) return;
			if (!sim.Paused)
			{
				if (testedResume && sim.SimTime>frozenTime)
				{
					bool ok=sim.SimTime-frozenTime<1;
					GD.Print($"Pause test: resumed at {sim.SimTime:F2}, no jump: {ok}");
					GetTree().Quit(ok?0:1);
				}
				return;
			}
			if (frozenAt==0)
			{
				frozenTime=sim.SimTime;
				frozenAt=Time.GetTicksMsec();
				GD.Print($"Pause test: frozen at {frozenTime:F2}");
			}
			if (sim.SimTime!=frozenTime || audio.Speaking!=null || source.Lines.Count!=0)
			{
				GD.PushError("Pause test: clock or commentary active");
				GetTree().Quit(1);
				return;
			}
			if (!testedResume && Time.GetTicksMsec()-frozenAt>=(source is EmbeddedWorldSource ? 1200UL : 45000UL))
			{
				if (DisplayServer.GetName()!="headless")
					GD.Print($"Pause capture: {GetViewport().GetTexture().GetImage().SavePng(pauseCapture!)}");
				testedResume=true;
				Press();
			}
		}
#endif
	}
	public override void _ExitTree()
	{
		if (sim != null) GD.Print($"Service: {sim.SimTime:F1}s, stops {sim.Stops}, conflicts {sim.Conflicts}");
		source?.Dispose();
	}
}
