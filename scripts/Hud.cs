using Godot;
using System.Collections.Generic;

namespace SpaceGame;

/// <summary>
/// Everything drawn over the game, above the post pass (layer 20 vs 10), in the style of the field notebook:
///   - the interaction prompt ("[E] Read the terminal"),
///   - subtitles (mission control, the surveyor's own notes),
///   - the terminal (monospace, typed out line by line),
///   - the journal (J): current objective and entries, on a parchment page.
/// One instance; game code reaches it through Hud.Instance.
/// </summary>
public partial class Hud : CanvasLayer
{
	public static Hud? Instance { get; private set; }

	/// A terminal or the journal is open: the player stops moving and the mouse is free.
	public bool ModalOpen => _terminal.Visible || _journal.Visible;

	private Label _prompt = null!;   // a plain Label with its own background box
	private Label _subtitle = null!;
	private PanelContainer _terminal = null!;
	private Label _terminalText = null!;
	private Label _terminalTitle = null!;
	private PanelContainer _journal = null!;
	private Label _journalObjective = null!;
	private VBoxContainer _journalEntries = null!;

	private readonly Queue<(string text, float seconds)> _subs = new();
	private float _subTimer;
	private string[] _terminalLines = System.Array.Empty<string>();
	private float _typed;   // characters revealed so far

	private static readonly Font Mono = new SystemFont { FontNames = new[] { "Consolas", "DejaVu Sans Mono", "Liberation Mono", "monospace" } };
	private static readonly Font Serif = new SystemFont { FontNames = new[] { "Georgia", "Palatino Linotype", "DejaVu Serif", "serif" } };

	public override void _EnterTree() => Instance = this;
	public override void _ExitTree() { if (Instance == this) Instance = null; }

	public override void _Ready()
	{
		Layer = 20;   // above the palette/paper pass: text stays crisp and readable

		// prompt
		_prompt = Text(Mono, 18, Palette.Parchment);
		_prompt.AddThemeStyleboxOverride("normal", BoxStyle(Palette.Charcoal, 0.8f, Palette.Burnt));
		_prompt.HorizontalAlignment = HorizontalAlignment.Center;
		_prompt.CustomMinimumSize = new Vector2(380, 0);
		_prompt.Modulate = new Color(1, 1, 1, 0);
		Anchor(_prompt, 0.5f, 0.62f);   // above the surveyor's shoulders, not on their back
		AddChild(_prompt);

		// subtitles
		_subtitle = Text(Serif, 24, Palette.Parchment);
		_subtitle.AddThemeColorOverride("font_shadow_color", new Color(Palette.Charcoal, 0.9f));
		_subtitle.AddThemeConstantOverride("shadow_offset_x", 2);
		_subtitle.AddThemeConstantOverride("shadow_offset_y", 2);
		_subtitle.HorizontalAlignment = HorizontalAlignment.Center;
		_subtitle.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		_subtitle.CustomMinimumSize = new Vector2(1000, 0);
		Anchor(_subtitle, 0.5f, 0.88f);
		AddChild(_subtitle);

		// terminal
		_terminal = Box(Palette.Charcoal, 0.94f, Palette.Burnt);
		var tv = new VBoxContainer { CustomMinimumSize = new Vector2(860, 420) };
		tv.AddThemeConstantOverride("separation", 14);
		_terminalTitle = Text(Mono, 16, Palette.Vivid);
		_terminalText = Text(Mono, 20, Palette.Parchment);
		_terminalText.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		_terminalText.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
		var tFoot = Text(Mono, 14, Palette.Faded);
		tFoot.Text = "[E] / [Esc]  close";
		tv.AddChild(_terminalTitle);
		tv.AddChild(_terminalText);
		tv.AddChild(tFoot);
		_terminal.AddChild(tv);
		Anchor(_terminal, 0.5f, 0.45f);
		_terminal.Visible = false;
		AddChild(_terminal);

		// journal
		_journal = Box(Palette.Parchment, 0.97f, Palette.Burnt);
		var jv = new VBoxContainer { CustomMinimumSize = new Vector2(620, 640) };
		jv.AddThemeConstantOverride("separation", 10);
		var jt = Text(Serif, 30, Palette.Charcoal);
		jt.Text = "Field notes";
		var jo = Text(Mono, 13, Palette.Burnt);
		jo.Text = "CURRENT TASK";
		_journalObjective = Text(Serif, 20, Palette.Charcoal);
		_journalObjective.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		_journalEntries = new VBoxContainer();
		_journalEntries.AddThemeConstantOverride("separation", 12);
		var scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
		scroll.AddChild(_journalEntries);
		_journalEntries.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		var jf = Text(Mono, 13, Palette.Slate);
		jf.Text = "[J] / [Esc]  close";
		foreach (var c in new Control[] { jt, jo, _journalObjective, new HSeparator(), scroll, jf }) jv.AddChild(c);
		_journal.AddChild(jv);
		Anchor(_journal, 0.72f, 0.5f);
		_journal.Visible = false;
		AddChild(_journal);
	}

	// ---------- API ----------

	public void ShowPrompt(string? text)
	{
		// shown/hidden by alpha: cheap, and the Label keeps its size between prompts
		_prompt.Modulate = new Color(1, 1, 1, text != null && !ModalOpen ? 1f : 0f);
		if (text != null) _prompt.Text = text;
	}

	/// Queue a subtitle line; lines play one after another.
	public void Subtitle(string text, float seconds = 4.5f) => _subs.Enqueue((text, seconds));

	public void ShowTerminal(string title, params string[] lines)
	{
		_terminalTitle.Text = title;
		_terminalLines = lines;
		_typed = 0f;
		_terminalText.Text = "";
		_terminal.Visible = true;
		_journal.Visible = false;
		Input.MouseMode = Input.MouseModeEnum.Visible;
	}

	public void SetObjective(string text) => _journalObjective.Text = text;

	public void AddJournal(string title, string text)
	{
		var t = Text(Serif, 18, Palette.Burnt);
		t.Text = title;
		var b = Text(Serif, 17, Palette.Petrol);
		b.Text = text;
		b.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		b.CustomMinimumSize = new Vector2(580, 0);
		_journalEntries.AddChild(t);
		_journalEntries.AddChild(b);
		_journalEntries.MoveChild(b, 0);   // newest first
		_journalEntries.MoveChild(t, 0);
		Subtitle("(Journal updated: " + title + ")", 2.5f);
	}

	public void ToggleJournal()
	{
		_journal.Visible = !_journal.Visible;
		_terminal.Visible = false;
		Input.MouseMode = _journal.Visible ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
	}

	public void CloseModals()
	{
		_journal.Visible = false;
		_terminal.Visible = false;
		Input.MouseMode = Input.MouseModeEnum.Captured;
	}

	// ---------- frame ----------

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		// subtitles: show the head of the queue, fade in/out
		if (_subTimer > 0f) _subTimer -= dt;
		if (_subTimer <= 0f && _subs.Count > 0)
		{
			var (text, secs) = _subs.Dequeue();
			_subtitle.Text = text;
			_subTimer = secs;
		}
		float a = _subTimer <= 0f ? 0f : Mathf.Clamp(Mathf.Min(_subTimer, 0.6f) / 0.6f, 0f, 1f);
		_subtitle.Modulate = new Color(1, 1, 1, a);

		// terminal: type the text out
		if (_terminal.Visible)
		{
			string full = string.Join("\n", _terminalLines);
			if (_typed < full.Length)
			{
				_typed = Mathf.Min(full.Length, _typed + dt * 55f);
				_terminalText.Text = full[..(int)_typed] + ((int)(_typed * 2) % 2 == 0 ? "_" : " ");
			}
			else _terminalText.Text = full;
		}
	}

	public override void _UnhandledInput(InputEvent e)
	{
		if (e.IsActionPressed("journal")) { ToggleJournal(); GetViewport().SetInputAsHandled(); }
		else if (ModalOpen && (e.IsActionPressed("ui_cancel") || (e.IsActionPressed("interact") && _terminal.Visible)))
		{
			CloseModals();
			GetViewport().SetInputAsHandled();
		}
	}

	// ---------- helpers ----------

	private static PanelContainer Box(Color bg, float alpha, Color border)
	{
		var p = new PanelContainer();
		p.AddThemeStyleboxOverride("panel", BoxStyle(bg, alpha, border));
		return p;
	}

	private static StyleBoxFlat BoxStyle(Color bg, float alpha, Color border) => new()
	{
			BgColor = new Color(bg, alpha),
			BorderColor = border,
			BorderWidthBottom = 2, BorderWidthTop = 2, BorderWidthLeft = 2, BorderWidthRight = 2,
			ContentMarginLeft = 22, ContentMarginRight = 22, ContentMarginTop = 14, ContentMarginBottom = 14,
			CornerRadiusBottomLeft = 2, CornerRadiusBottomRight = 2, CornerRadiusTopLeft = 2, CornerRadiusTopRight = 2,
	};

	private static Label Text(Font font, int size, Color color)
	{
		var l = new Label();
		l.AddThemeFontOverride("font", font);
		l.AddThemeFontSizeOverride("font_size", size);
		l.AddThemeColorOverride("font_color", color);
		return l;
	}

	/// Centre a control on a point given in fractions of the screen (stays put on resize and ultrawide).
	private static void Anchor(Control c, float fx, float fy)
	{
		c.AnchorLeft = c.AnchorRight = fx;
		c.AnchorTop = c.AnchorBottom = fy;
		c.GrowHorizontal = Control.GrowDirection.Both;
		c.GrowVertical = Control.GrowDirection.Both;
	}
}
