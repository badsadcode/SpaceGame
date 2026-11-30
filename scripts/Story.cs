using Godot;

namespace SpaceGame;

/// <summary>
/// The Observation of Tomorrow, first slice (design document, sections 3 and 4: landing site, Station 06).
///
///   1. Landing: mission control's briefing. Task: reach Station 06.
///   2. Station 06 terminal: the impossible entry. A footprint, bearing 031 from the station, recorded while the
///      station says no observer was present. Task: find it.
///   3. The footprint is there in the untouched dust: one print, no trail. Examined, it is your boot, your size.
///      Task: report back to the terminal.
///   4. The terminal has already logged your arrival, and a new entry that has not happened yet (the calibration
///      field: the next slice).
///
/// The station clock runs from 08:13:40 at landing, so you usually reach the station just after the footprint's
/// timestamp (08:14:03). Arrive faster and the terminal shows it as the next scheduled observation instead.
/// </summary>
public partial class Story : Node
{
	public enum Stage { Landing, ReadLog, FindPrint, ReportBack, NextSlice }
	public Stage Current { get; private set; } = Stage.Landing;

	private const double ClockStart = 8 * 3600 + 13 * 60 + 40;   // 08:13:40
	private const double PrintTime = 8 * 3600 + 14 * 60 + 3;     // 08:14:03
	private double _clock = ClockStart;
	private double? _printExaminedAt;

	public static Vector2 PrintXZ => PrintPos();
	public static Vector2 PrintDirection => -BearingDir();   // the print points toward the station, as if walking up to it

	private Hud Hud => Hud.Instance!;

	private Interactable _terminal = null!;
	private Interactable _print = null!;
	private GpuParticles3D _wisp = null!;
	private float _wispTimer = 2f;

	/// Bearing 031 (clockwise from north, north = -Z), 14 m from the station.
	private static Vector2 BearingDir() => new(Mathf.Sin(Mathf.DegToRad(31f)), -Mathf.Cos(Mathf.DegToRad(31f)));
	private static Vector2 PrintPos() => Terrain.StationXZ + BearingDir() * 14f;
	/// Where the terminal is: at the shelter door (the shelter is turned -25 degrees; its door faces local +Z).
	public static Vector2 DoorXZ => Terrain.StationXZ + new Vector2(-1.6f, 3.6f).Rotated(Mathf.DegToRad(25f));

	public override void _Ready()
	{
		var door = DoorXZ;
		_terminal = new Interactable { Prompt = "[E]  Read the station log", Radius = 3f, OnUse = UseTerminal };
		_terminal.Position = new Vector3(door.X, Terrain.HeightAt(door.X, door.Y) + 1f, door.Y);
		AddChild(_terminal);

		var p = PrintPos();
		_print = new Interactable { Prompt = "[E]  Examine the footprint", Radius = 3.2f, Enabled = false, OnUse = UsePrint };
		_print.Position = new Vector3(p.X, Terrain.HeightAt(p.X, p.Y) + 0.2f, p.Y);
		AddChild(_print);
		_wisp = MakeWisp();
		_wisp.Position = _print.Position;
		AddChild(_wisp);

		Hud.SetObjective("Reach Station 06. The orange shelter on the plateau, to the right of the landing site.");
		Hud.Subtitle("MISSION CONTROL: Station Six is still transmitting.", 4f);
		Hud.Subtitle("MISSION CONTROL: Engineering says the instruments are healthy.", 4f);
		Hud.Subtitle("MISSION CONTROL: We need someone to tell us what they are measuring.", 5f);
		Hud.AddJournal("Assignment", "Check the instruments at Station 06. Retrieve the observation record. Report back. Routine, they said.");
	}

	public override void _Process(double delta)
	{
		_clock += delta;
		// until it has been examined, a faint wisp of dust lifts from the print every few seconds
		if (Current >= Stage.ReportBack) return;
		_wispTimer -= (float)delta;
		if (_wispTimer > 0f) return;
		_wispTimer = 3.5f;
		_wisp.Restart();
	}

	private static GpuParticles3D MakeWisp() => new()
	{
		Amount = 14,
		Lifetime = 2.2,
		OneShot = true,
		Explosiveness = 0.4f,
		Emitting = false,
		ProcessMaterial = new ParticleProcessMaterial
		{
			EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
			EmissionBoxExtents = new Vector3(0.12f, 0.02f, 0.18f),
			Direction = Vector3.Up,
			Spread = 12f,
			InitialVelocityMin = 0.15f,
			InitialVelocityMax = 0.4f,
			Gravity = new Vector3(0.05f, 0.05f, 0f),
			ScaleMin = 0.8f,
			ScaleMax = 1.6f,
			Color = Palette.Faded.Lerp(Palette.Parchment, 0.4f),
			ColorRamp = new GradientTexture1D { Gradient = new Gradient { Offsets = new[] { 0f, 0.25f, 1f }, Colors = new[] { new Color(1, 1, 1, 0), new Color(1, 1, 1, 0.5f), new Color(1, 1, 1, 0) } } },
		},
		DrawPass1 = new QuadMesh
		{
			Size = new Vector2(0.12f, 0.12f),
			Material = new StandardMaterial3D
			{
				BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true,
				AlbedoTexture = new GradientTexture2D
				{
					Gradient = new Gradient { Offsets = new[] { 0f, 1f }, Colors = new[] { new Color(1, 1, 1, 1), new Color(1, 1, 1, 0) } },
					Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1f, 0.5f), Width = 32, Height = 32,
				},
			},
		},
		VisibilityAabb = new Aabb(new Vector3(-2, -1, -2), new Vector3(4, 5, 4)),
	};

	private static string Clock(double t)
	{
		int s = (int)t;
		return $"{s / 3600:00}:{s / 60 % 60:00}:{s % 60:00}";
	}

	private void UseTerminal()
	{
		switch (Current)
		{
			case Stage.Landing:
			case Stage.ReadLog:
			case Stage.FindPrint:
			{
				bool happened = _clock >= PrintTime;
				Hud.ShowTerminal($"STATION 06  ·  OBSERVATION RECORD  ·  STATION CLOCK {Clock(_clock)}",
					"Instrument self-test ........ PASS",
					"Instruments in agreement .... 6 / 6",
					"",
					happened ? "08:14:03  Local surface disturbance." : "NEXT SCHEDULED OBSERVATION",
					happened ? "          One human footprint, bearing 031, 14 m." : "08:14:03  Local surface disturbance.",
					happened ? "          Observer not yet present." : "          One human footprint, bearing 031, 14 m.",
					happened ? "" : "          Observer not yet present.",
					"",
					"End of record.");
				if (Current != Stage.FindPrint)
				{
					Current = Stage.FindPrint;
					_print.Enabled = true;
					Hud.SetObjective("Find the recorded footprint: bearing 031 from the station (just east of north), about 14 m.");
					Hud.AddJournal("The record", happened
						? "The station logged a human footprint at 08:14:03, fourteen metres from the shelter. It also logged that no observer was present. I am the only observer on this planet."
						: "The station expects a human footprint at 08:14:03, fourteen metres from the shelter. It has scheduled it, the way one schedules a sunrise.");
				}
				break;
			}
			case Stage.ReportBack:
			case Stage.NextSlice:
				Hud.ShowTerminal($"STATION 06  ·  OBSERVATION RECORD  ·  STATION CLOCK {Clock(_clock)}",
					"08:14:03  Local surface disturbance.",
					"          One human footprint, bearing 031, 14 m.",
					"          Observer not yet present.",
					"",
					$"{Clock(_printExaminedAt ?? _clock)}  Observer present. Footprint examined.",
					"",
					"09:02:40  Calibration field: one stone displaced, 0.4 m west.",
					"          Observer present.",
					"",
					"End of record.");
				if (Current == Stage.ReportBack)
				{
					Current = Stage.NextSlice;
					Hud.SetObjective("The record now describes something at the calibration field that has not happened yet. (The calibration field is the next part being built.)");
					Hud.AddJournal("Already written", "My visit to the footprint is in the log, with the minute I made it. Below it, a new entry: a stone at the calibration field, moved 0.4 m west, at 09:02:40. The station clock says it is not yet nine.");
				}
				break;
		}
	}

	private void UsePrint()
	{
		if (Current != Stage.FindPrint) return;
		_printExaminedAt = _clock;
		Current = Stage.ReportBack;
		_print.Enabled = false;
		Hud.Subtitle("One print. No trail leading to it, none leading away.", 4.5f);
		Hud.Subtitle("My size. My tread. I have not been here.", 4.5f);
		Hud.SetObjective("Report back to the Station 06 terminal.");
		Hud.AddJournal("The footprint", "Exactly where the record said. A single boot print in dust nobody has crossed: no trail to it, none away. I set my own boot beside it. Same size, same tread, same wear on the heel.");
	}
}
