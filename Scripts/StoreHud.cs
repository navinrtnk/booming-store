// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using Godot;

namespace BoomingStore;

/// <summary>Native, resolution-aware Godot controls. The world remains interactive between panels.</summary>
public partial class StoreHud : CanvasLayer
{
    private StoreGame _game = null!;
    private Control _root = null!;
    private VBoxContainer _catalog = null!, _inspector = null!;
    private Label _reputation = null!;
    private Label _cash = null!, _day = null!, _revenue = null!, _status = null!, _detail = null!;
    private Button _open = null!, _fullscreen = null!, _morning = null!, _stop = null!;
    private readonly List<Control> _panels = [];
    private readonly List<Button> _speed = [];
    private static readonly float[] Speeds = [StoreGame.SlowSpeed, StoreGame.MediumSpeed, StoreGame.FastSpeed];
    private Button _pause = null!, _sales = null!;
    private Control _catalogPanel = null!, _inspectorPanel = null!;
    private Label? _customerMood, _customerConcern;
    private Button? _chatCustomer, _offerCustomer, _helpCheckout;
    private Button _customerAlert = null!;
    private Shopper? _alertedShopper;
    private readonly HashSet<Control> _collapsed = [];
    private readonly Dictionary<Control, Button> _panelTabs = [];
    private readonly Dictionary<Control, Tween> _transitions = [];
    private int _lastSales = -1;
    private int _lastMarketDay = -1;
    private float _lastSpeed = float.NaN;
    private static readonly Color Ink = new("182338"), Muted = new("535e71"), Paper = new("f5f5f8"), Accent = new("775824");
    public void Build(StoreGame game)
    {
        _game = game;
        _root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore }; _root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect); AddChild(_root);
        _root.Theme = new Theme();
        _root.AddThemeFontSizeOverride("font_size", 17);
        var top = Panel(24, 20, -24, 100, true);
        var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 5); top.AddChild(row);
        var brand = new VBoxContainer { CustomMinimumSize = new(176, 0) }; row.AddChild(brand);
        brand.AddChild(Label("BOOMING STORE", 21)); brand.AddChild(_reputation = Label("Electronics · new business", 12, Muted));
        row.AddChild(Stat("AVAILABLE CASH", out _cash)); row.AddChild(Stat("SESSION SALES", out _revenue)); var tradingDay = Stat("STORE CLOCK", out _day); tradingDay.CustomMinimumSize = new(154, 0); row.AddChild(tradingDay);
        row.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        var actions = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        actions.AddThemeConstantOverride("separation", 3);
        row.AddChild(actions);
        _day.AddThemeFontSizeOverride("font_size", 17);
        _pause = Button("Pause", game.TogglePause, "Pause or resume · Space");
        _pause.CustomMinimumSize = new(84, 34); actions.AddChild(_pause);
        var arrows = new[] { "▸", "▸▸", "▸▸▸" };
        var names = new[] { "Slow · 0.6× · 4", "Medium · 1× · 5", "Fast · 2× · 6" };
        for (var i = 0; i < Speeds.Length; i++)
        {
            var speed = Speeds[i];
            var button = Button(arrows[i], () => game.SetSpeed(speed), names[i]);
            button.CustomMinimumSize = new(42, 34); button.ClipText = false;
            actions.AddChild(button); _speed.Add(button);
        }
        _fullscreen = Button("Fullscreen", () => game.SetFullscreen(!game.Preferences.Fullscreen), "F11 or Alt+Enter"); actions.AddChild(_fullscreen);
        actions.AddChild(Button("UI", ToggleChrome, "Tab · show only the top store bar"));
        actions.AddChild(Button("Staff", ShowStaff));
        actions.AddChild(_sales = Button("Rivals", ShowSalesOverview, "Compare product and brand sales across all three stores"));
        actions.AddChild(_newsButton = Button("News", ShowNews, "Neighborhood news history"));
        _newsButton.CustomMinimumSize = new(66, 34);
        actions.AddChild(Button("Overview", ShowStoreOverview, "Day, week and month · O"));
        var gameMenu = Button("Game", ShowGameMenu, "Skip to 7 AM · Save F5 · Load F9");
        gameMenu.ClipText = false;
        actions.AddChild(gameMenu);
        _open = Button("Open store  →", game.ToggleOpen); _open.CustomMinimumSize = new(132, 34); StyleButton(_open, true); actions.AddChild(_open);

        var left = Panel(24, 120, 292, -90); _catalogPanel = (Control)left.GetParent();
        var library = new VBoxContainer(); library.AddThemeConstantOverride("separation", 10); left.AddChild(library);
        library.AddChild(PanelHeading("CATALOG", _catalogPanel));
        var tabs = new GridContainer { Columns = 2 }; tabs.AddThemeConstantOverride("h_separation", 6); tabs.AddThemeConstantOverride("v_separation", 6); library.AddChild(tabs);
        foreach (var c in new[] { "TVs", "Computers", "Audio", "Furniture", "Objects", "Displays", "Decor" })
        { var category = c; tabs.AddChild(Button(c, () => { game.Category = category; RefreshCatalog(); })); }
        var scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        library.AddChild(scroll); _catalog = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }; _catalog.AddThemeConstantOverride("separation", 8); scroll.AddChild(_catalog);
        library.AddChild(Wrap("Click an empty display to order one replacement.", 12));

        var right = Panel(-310, 120, -24, 742, false, true); _inspectorPanel = (Control)right.GetParent();
        var details = new VBoxContainer(); right.AddChild(details);
        details.AddChild(PanelHeading("DETAILS", _inspectorPanel));
        var inspectorScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        inspectorScroll.SizeFlagsVertical = Control.SizeFlags.ExpandFill; details.AddChild(inspectorScroll); _inspector = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }; _inspector.AddThemeConstantOverride("separation", 10); inspectorScroll.AddChild(_inspector);

        foreach (var (panel, title, rightSide) in new[] { (_catalogPanel, "Catalog", false), (_inspectorPanel, "Details", true) })
        {
            var tab = Button(title + (rightSide ? "  ‹" : "  ›"), () => { _collapsed.Remove(panel); UpdatePanels(); });
            tab.SetAnchorsAndOffsetsPreset(rightSide ? Control.LayoutPreset.TopRight : Control.LayoutPreset.TopLeft);
            tab.OffsetLeft = rightSide ? -24 - tab.CustomMinimumSize.X : 24;
            tab.OffsetTop = 120;
            tab.OffsetRight = tab.OffsetLeft + tab.CustomMinimumSize.X;
            tab.OffsetBottom = tab.OffsetTop + tab.CustomMinimumSize.Y;
            _root.AddChild(tab); _panelTabs.Add(panel, tab);
        }
        BuildBottomBar();
        BuildNewsAlert();
        UpdatePanels(false); RefreshCatalog(); RefreshInspector(); RefreshStats();
    }

    private void BuildBottomBar()
    {
        var bottom = Panel(24, -76, -24, -18, true, false, true);
        bottom.GetParent().Name = "BottomBar";
        bottom.AddThemeConstantOverride("margin_top", 4);
        bottom.AddThemeConstantOverride("margin_bottom", 4);
        var bar = new HBoxContainer(); bar.AddThemeConstantOverride("separation", 12); bottom.AddChild(bar);
        var actions = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        bar.AddChild(actions);
        actions.AddChild(BuildTools());
        actions.AddChild(_stop = Button("Stop", _game.Keeper.Cancel));
        _morning = Button("Skip to 7 AM", () => _game.SkipToMorning());
        actions.AddChild(_morning);

        var messages = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        messages.AddThemeConstantOverride("separation", 0);
        bar.AddChild(messages);
        _status = Label("", 15);
        _detail = Label("", 12, Muted);
        messages.AddChild(_status);
        messages.AddChild(_detail);

        _customerAlert = Button("", () =>
        {
            if (_alertedShopper == null) return;
            if (_collapsed.Remove(_inspectorPanel)) UpdatePanels();
            _game.InspectShopper(_alertedShopper);
        }, "Inspect the shopper and see what would help");
        _customerAlert.CustomMinimumSize = new(255, 34);
        _customerAlert.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        _customerAlert.AddThemeStyleboxOverride("normal", Box(new("f5e7ca")));
        _customerAlert.AddThemeStyleboxOverride("hover", Box(new("efd9ac")));
        bar.AddChild(_customerAlert);
    }

    private Button BuildTools()
    {
        var menu = new PopupMenu { Name = "BuildTools" };
        _root.AddChild(menu);
        menu.AddThemeStyleboxOverride("panel", Box(Paper, 9, true));
        menu.AddThemeStyleboxOverride("hover", Box(new("d2dcec")));
        menu.AddThemeColorOverride("font_color", Ink);
        menu.AddThemeColorOverride("font_hover_color", Ink);
        menu.AddThemeColorOverride("font_disabled_color", new("818998"));
        menu.AddThemeFontSizeOverride("font_size", 15);
        (string Label, Action Select, Func<bool>? Enabled)[] tools =
        [
            ("Select · Esc", () => _game.SetTool("select"), null),
            ("Cutaway walls", _game.ToggleWalls, null),
            ("Draw walls", () => _game.SetTool("wall"), () => _game.Editing),
            ("Add windows", () => _game.SetTool("window"), () => _game.Editing),
            ("Add doors", () => _game.SetTool("door"), () => _game.Editing),
            ("Erase wall", () => _game.SetTool("erase"), () => _game.Editing),
            (StoreGame.FloorNames[0] + " floor", () => _game.SetFloor(0), () => _game.Editing),
            (StoreGame.FloorNames[1] + " floor", () => _game.SetFloor(1), () => _game.Editing),
            (StoreGame.FloorNames[2] + " floor", () => _game.SetFloor(2), () => _game.Editing),
            ("Undo · Ctrl+Z", _game.Undo, () => _game.CanUndo),
            ("Redo · Ctrl+Y", _game.Redo, () => _game.CanRedo)
        ];
        foreach (var tool in tools) menu.AddItem(tool.Label);
        var button = Button("Build", null, "Walls, floors, cutaway and edit history");
        button.Pressed += () =>
        {
            for (var i = 0; i < tools.Length; i++) menu.SetItemDisabled(i, tools[i].Enabled?.Invoke() == false);
            var origin = (Vector2I)button.GetScreenTransform().Origin;
            var top = Math.Max(0, origin.Y - 350);
            menu.Popup(new Rect2I(origin.X, top, 194, 350));
        };
        menu.IndexPressed += index => tools[index].Select();
        return button;
    }
    public bool Compact { get; private set; }
    internal void RestoreChrome(bool compact)
    {
        Compact = compact;
        UpdatePanels(false);
    }
    public void ToggleChrome()
    {
        Compact = !Compact; _game.CancelTool(); UpdatePanels();
    }
    private HBoxContainer PanelHeading(string title, Control panel)
    {
        var row = new HBoxContainer();
        var heading = Label(title, 12, Accent);
        heading.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        heading.VerticalAlignment = VerticalAlignment.Center;
        row.AddChild(heading);
        var toggle = Button(panel == _catalogPanel ? "‹" : "›", () => { _collapsed.Add(panel); UpdatePanels(); }, "Collapse " + title.ToLowerInvariant());
        toggle.CustomMinimumSize = new(30, 24);
        row.AddChild(toggle);
        return row;
    }
    private void UpdatePanels(bool animate = true)
    {
        if (Compact) HideNewsAlert();
        foreach (var control in _root.GetChildren().OfType<Control>())
        {
            if (control == _panels[0] || control == _newsAlert) continue;
            var tab = _panelTabs.FirstOrDefault(pair => pair.Value == control).Key;
            var visible = !Compact && (tab == null ? !_collapsed.Contains(control) : _collapsed.Contains(tab));
            if (_transitions.Remove(control, out var previous)) previous.Kill();
            if (!animate)
            {
                control.Visible = visible;
                continue;
            }
            if (!control.Visible && !visible) continue;
            control.PivotOffset = new(control == _inspectorPanel ? control.Size.X : 0, control.Size.Y / 2);
            if (visible && !control.Visible)
            {
                control.Modulate = new Color(1, 1, 1, 0);
                control.Scale = new(.96f, .98f);
                control.Show();
            }
            var tween = CreateTween().SetParallel().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            _transitions[control] = tween;
            tween.TweenProperty(control, "modulate:a", visible ? 1f : 0f, .18);
            tween.TweenProperty(control, "scale", visible ? Vector2.One : new Vector2(.96f, .98f), .18);
            tween.Finished += () =>
            {
                control.Visible = visible;
                _transitions.Remove(control);
            };
        }
    }
    private void ShowGameMenu()
    {
        var popup = new AcceptDialog { Title = "Your store", OkButtonText = "Done" }; _root.AddChild(popup);
        var box = new VBoxContainer(); box.AddThemeConstantOverride("separation", 10); popup.AddChild(box);
        var note = Wrap("Continue returns to your saved shop with its shoppers, baskets, checkout lines, staff tasks, and clock. The game saves every active minute and when you quit normally."); note.AddThemeColorOverride("font_color", Paper); box.AddChild(note);
        var morning = Button("Skip to 7 AM · N", () => { if (_game.SkipToMorning()) popup.QueueFree(); });
        UpdateMorningButton(morning);
        box.AddChild(morning);
        box.AddChild(Button("Audio settings · M to mute", () => { popup.Hide(); popup.QueueFree(); ShowAudioSettings(); }));
        box.AddChild(Button("Save game · F5", () => { _game.Save(); popup.QueueFree(); }));
        void Confirm(string title, string text, Action action)
        {
            var dialog = new ConfirmationDialog { Title = title, DialogText = text, OkButtonText = "Continue" }; _root.AddChild(dialog);
            dialog.Confirmed += () => { action(); dialog.QueueFree(); popup.QueueFree(); }; dialog.Canceled += () => dialog.QueueFree(); dialog.PopupCentered(new(470, 180));
        }
        box.AddChild(Button("Load game · F9", () => Confirm("Load saved game?", "Replace this session with your last saved shop?", () => _game.TryLoad())));
        box.AddChild(Button("New neighborhood shop · $5,000", () => Confirm("Start a new store?", "Start with one display table, no stock or employees, and $5,000? This store will be archived first.", _game.NewStore)));
        if (_game.State.Market != null) box.AddChild(Button("View neighborhood", () => { _game.Camera.ShowNeighborhood(); popup.QueueFree(); }));
        box.AddChild(Button("Restore archived store", () =>
        {
            var archives = new AcceptDialog { Title = "Archived stores", OkButtonText = "Done" }; _root.AddChild(archives);
            var list = new VBoxContainer(); archives.AddChild(list);
            var files = _game.Archives();
            if (files.Length == 0) list.AddChild(Label("No archived stores yet.", 15, Paper));
            foreach (var file in files)
            {
                var path = file;
                list.AddChild(Button(System.IO.Path.GetFileNameWithoutExtension(file), () => Confirm("Restore archive?", "Your current store will be archived first.", () => { _game.RestoreArchive(path); archives.QueueFree(); })));
            }
            archives.Confirmed += () => archives.QueueFree(); archives.Canceled += () => archives.QueueFree(); archives.PopupCentered(new(480, 350));
        }));
        popup.Confirmed += () => popup.QueueFree(); popup.Canceled += () => popup.QueueFree(); popup.PopupCentered(new(480, 478));
    }
    internal void ShowStaff()
    {
        var popup = new AcceptDialog { Title = "Employees & shifts", OkButtonText = "Done" }; _root.AddChild(popup);
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        popup.AddChild(scroll);
        var box = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 9);
        scroll.AddChild(box);
        var note = Wrap($"Up to 3 employees · ${Payroll.HourlyRate:N0} per store hour on shift. Shifts round to 15 minutes. The owner is unpaid. Wages ${_game.State.WageExpense:N2} · owed ${_game.State.WagesPayable:N2} · training ${_game.State.TrainingExpense:N2}.");
        note.AddThemeColorOverride("font_color", Paper); box.AddChild(note);
        var training = Wrap("Sales training costs $1,000 per level. Level 1 helps customers who have questions or are waiting. Levels 2–5 improve the odds of a sale on modest price differences.");
        training.AddThemeColorOverride("font_color", Paper); box.AddChild(training);
        void Refresh() { popup.Hide(); popup.QueueFree(); ShowStaff(); }
        foreach (var role in Enum.GetValues<EmployeeRole>())
        {
            var chosen = role;
            var hire = Button(role == EmployeeRole.Sales ? "Hire Sales · Level 1 · $1,000" : "Hire · " + role,
                () => { _game.Staff.Hire(chosen); Refresh(); });
            hire.Disabled = _game.State.Employees.Count >= 3 || role == EmployeeRole.Sales && _game.State.Cash < SalesTraining.LevelCost; box.AddChild(hire);
        }
        for (var i = 0; i < _game.State.Employees.Count; i++)
        {
            var index = i; var employee = _game.State.Employees[i];
            var shift = employee.ClockOutRequested ? "finishing delivery" : employee.Summoned ? $"on shift · {employee.ShiftHours:0.00} h" : "off shift";
            var rank = employee.Role == EmployeeRole.Sales ? $" · Level {employee.TrainingLevel}" : "";
            box.AddChild(Label($"Employee {i + 1} · {employee.Role}{rank} · {shift}", 14, Paper));
            var row = new HBoxContainer(); box.AddChild(row);
            var clock = Button(employee.Summoned ? "Dismiss / clock out" : "Summon / clock in", () => { if (employee.Summoned) _game.Staff.ClockOut(index); else _game.Staff.Summon(index); Refresh(); });
            clock.Disabled = employee.ClockOutRequested; row.AddChild(clock);
            clock.CustomMinimumSize = new(200, 34);
            var nextRole = (EmployeeRole)(((int)employee.Role + 1) % 3);
            var needsTraining = nextRole == EmployeeRole.Sales && employee.TrainingLevel == 0;
            var role = Button($"Assign to {nextRole}", () => { _game.Staff.SetRole(index, nextRole); Refresh(); });
            role.ClipText = false;
            role.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            var canAffordTraining = _game.State.Cash >= SalesTraining.LevelCost;
            var busy = employee.Target != 0 || _game.Staff.HasPayment(employee);
            role.Disabled = busy || needsTraining && !canAffordTraining;
            role.TooltipText = busy ? "Available after their current task" : needsTraining ? "Includes $1,000 for Level 1 training" : $"Assign to {nextRole}";
            row.AddChild(role);
            row.AddChild(Button("Fire", () => { _game.Staff.Dismiss(index); Refresh(); }));
            if (needsTraining) box.AddChild(Wrap(canAffordTraining ? "First Sales assignment includes $1,000 training." : "You need $1,000 for Level 1 Sales training.", 12, Paper));
            if (employee.Role == EmployeeRole.Sales && employee.TrainingLevel < SalesTraining.MaxLevel)
            {
                var train = Button($"Train to level {employee.TrainingLevel + 1} · $1,000", () => { _game.Staff.TrainSales(index); Refresh(); });
                train.Disabled = _game.State.Cash < SalesTraining.LevelCost;
                box.AddChild(train);
            }
        }
        popup.Confirmed += () => popup.QueueFree(); popup.Canceled += () => popup.QueueFree(); popup.PopupCentered(new(565, 560));
    }
    private void ShowAudioSettings()
    {
        var popup = new AcceptDialog { Title = "Shop audio", OkButtonText = "Done" };
        _root.AddChild(popup);
        var content = new VBoxContainer(); content.AddThemeConstantOverride("separation", 9); popup.AddChild(content);
        var introduction = Wrap("Character chatter, store sounds and the boutique theme.", 14);
        introduction.AddThemeColorOverride("font_color", new("d9ded5")); content.AddChild(introduction);
        var mute = new CheckBox { Text = "Mute all sound", ButtonPressed = _game.Preferences.Muted }; content.AddChild(mute);
        mute.Toggled += value => { _game.Preferences.Muted = value; _game.SavePreferences(); };
        void Slider(string title, float value, Action<float> change)
        {
            var heading = Label(title + $" · {value * 100:0}%", 14, Paper); content.AddChild(heading);
            var slider = new HSlider { MinValue = 0, MaxValue = 1, Step = .05, Value = value, CustomMinimumSize = new(340, 24) };
            content.AddChild(slider);
            slider.ValueChanged += number => { heading.Text = title + $" · {number * 100:0}%"; change((float)number); _game.SavePreferences(); };
        }
        Slider("Master", _game.Preferences.Master, value => _game.Preferences.Master = value);
        Slider("Voices", _game.Preferences.Voices, value => _game.Preferences.Voices = value);
        Slider("Store effects", _game.Preferences.Effects, value => _game.Preferences.Effects = value);
        Slider("Music", _game.Preferences.Music, value => _game.Preferences.Music = value);
        popup.Confirmed += () => popup.QueueFree(); popup.Canceled += () => popup.QueueFree();
        popup.PopupCentered(new(410, 390));
    }
    private MarginContainer Panel(float left, float top, float right, float bottom, bool rightStretch = false, bool rightAnchored = false, bool bottomAnchored = false)
    {
        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        panel.AnchorLeft = rightAnchored ? 1 : 0; panel.AnchorRight = rightAnchored || rightStretch ? 1 : 0;
        panel.AnchorTop = bottomAnchored ? 1 : 0; panel.AnchorBottom = bottomAnchored || bottom < 0 ? 1 : 0;
        panel.OffsetLeft = left; panel.OffsetRight = right; panel.OffsetTop = top; panel.OffsetBottom = bottom;
        panel.AddThemeStyleboxOverride("panel", Box(Paper, 12, true)); _root.AddChild(panel); _panels.Add(panel);
        var margin = new MarginContainer(); foreach (var side in new[] { "left", "right" }) margin.AddThemeConstantOverride("margin_" + side, 16);
        margin.AddThemeConstantOverride("margin_top", 13); margin.AddThemeConstantOverride("margin_bottom", 13); panel.AddChild(margin); return margin;
    }
    private static StyleBoxFlat Box(Color color, int radius = 7, bool shadow = false) => new()
    {
        BgColor = color, CornerRadiusTopLeft = radius, CornerRadiusTopRight = radius, CornerRadiusBottomLeft = radius, CornerRadiusBottomRight = radius,
        ContentMarginLeft = 12, ContentMarginRight = 12, ContentMarginTop = 8, ContentMarginBottom = 8,
        ShadowColor = new(0, 0, 0, shadow ? .12f : 0), ShadowSize = shadow ? 8 : 0, ShadowOffset = new(0, 3)
    };
    private static Label Label(string text, int size = 16, Color? color = null)
    {
        var label = new Label { Text = text, MouseFilter = Control.MouseFilterEnum.Ignore, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
        label.AddThemeFontSizeOverride("font_size", size); label.AddThemeColorOverride("font_color", color ?? Ink); return label;
    }
    private static Label Wrap(string text, int size = 14, Color? color = null)
    { var label = Label(text, size, color ?? Muted); label.AutowrapMode = TextServer.AutowrapMode.WordSmart; label.TextOverrunBehavior = TextServer.OverrunBehavior.NoTrimming; label.CustomMinimumSize = new(160, 0); return label; }
    private static void StyleButton(Button button, bool active = false)
    {
        button.AddThemeStyleboxOverride("normal", Box(active ? Ink : new("e2e7ef")));
        button.AddThemeStyleboxOverride("hover", Box(active ? new("324565") : new("d2dcec")));
        button.AddThemeStyleboxOverride("pressed", Box(new("c2d0e7")));
        button.AddThemeStyleboxOverride("disabled", Box(new("e8ebf0")));
        button.AddThemeColorOverride("font_color", active ? Paper : Ink);
        button.AddThemeColorOverride("font_hover_color", active ? Paper : Ink);
        button.AddThemeColorOverride("font_disabled_color", new("a4aaa0"));
    }
    private static Button Button(string text, Action? action, string tooltip = "")
    {
        var b = new Button { Text = text, TooltipText = tooltip, FocusMode = Control.FocusModeEnum.None, MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            ClipText = true, CustomMinimumSize = new(text.Length <= 12 ? text.Length * 8 + 28 : 0, 34) };
        b.AddThemeFontSizeOverride("font_size", 14); StyleButton(b); if (action != null) b.Pressed += action; return b;
    }
    private static VBoxContainer Stat(string heading, out Label value)
    {
        var v = new VBoxContainer { CustomMinimumSize = new(110, 0) }; v.AddChild(Label(heading, 11, Muted)); value = Label("", 23); v.AddChild(value); return v;
    }
    public bool IsOverUi()
    {
        var mouse = _root.GetGlobalMousePosition();
        return _panels.Any(p => p.Visible && p.GetGlobalRect().HasPoint(mouse)) || _panelTabs.Values.Any(p => p.Visible && p.GetGlobalRect().HasPoint(mouse)) || _root.GetChildren().OfType<Window>().Any(w => w.Visible);
    }
    private static void Clear(Node n) { foreach (var c in n.GetChildren()) { n.RemoveChild(c); c.QueueFree(); } }
    public void RefreshCatalog()
    {
        Clear(_catalog);
        foreach (var p in Catalog.Products.Where(p => p.Category == _game.Category))
        {
            var product = p;
            var card = new PanelContainer(); card.AddThemeStyleboxOverride("panel", Box(new("e9edf4"))); _catalog.AddChild(card);
            var col = new VBoxContainer(); col.AddThemeConstantOverride("separation", 5); card.AddChild(col);
            var picture = new TextureRect { CustomMinimumSize = new(180, 112), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = Control.MouseFilterEnum.Ignore };
            col.AddChild(picture); _game.Pictures.Request(product, picture);
            col.AddChild(Label(p.Name, 16));
            if (p.Merchandise) col.AddChild(Label(p.Brand, 12, Accent));
            col.AddChild(Wrap(p.Description, 12));
            var row = new HBoxContainer(); col.AddChild(row);
            var button = Button($"Place ${NeighborhoodMarket.Quote(_game.State, p):N2}", () => _game.BeginPlace(product.Id), "Buy one unit and place it");
            button.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            row.AddChild(button);
            if (p.Merchandise && _game.State.Market != null) row.AddChild(Button("Info", () => ShowProductInfo(product), "View model profit, sales and price preference"));
        }
    }
    public void RefreshInspector()
    {
        if (_inspector == null) return;
        Clear(_inspector);
        _customerMood = _customerConcern = null;
        _chatCustomer = _offerCustomer = _helpCheckout = null;
        if (_game.SelectedShopper is { } shopper)
        {
            _inspector.AddChild(Label("CUSTOMER", 11, Accent));
            _inspector.AddChild(_customerMood = Label("", 20));
            _inspector.AddChild(_customerConcern = Wrap("", 13));
            _inspector.AddChild(_helpCheckout = Button("Work checkout · C", () => _game.Keeper.ServeCheckout()));
            _inspector.AddChild(Button("Look closer", () => _game.Camera.ZoomTo(shopper.Position)));
            _inspector.AddChild(_chatCustomer = Button("Chat about the shop", () => _game.Keeper.ApproachCustomer(shopper, false)));
            _inspector.AddChild(_offerCustomer = Button("Offer 5% off one item", () => _game.Keeper.ApproachCustomer(shopper, true)));
            _inspector.AddChild(Wrap("One personal offer per visit. The price goes no lower than your cost.", 12));
            RefreshCustomer(shopper);
            return;
        }
        var item = _game.Selected;
        _inspector.AddChild(Label(item == null ? "YOUR SHOP" : "SELECTED OBJECT", 11, Accent));
        if (item == null)
        {
            var title = Wrap(_game.Open ? "The doors are open." : $"Welcome to {_game.State.StoreName}.", 21);
            title.AddThemeColorOverride("font_color", Ink); _inspector.AddChild(title);
            _inspector.AddChild(Wrap(_game.Open ? "Watch shoppers explore your collection. Price, stock and access shape each visit." : _game.State.Market != null
                ? "Your table doubles as checkout and supply pickup. Use Info on a TV or sofa to compare prices, then place one to start trading."
                : "Add a checkout counter, supply cabinet and shelving from Displays, then stock products. B changes shelf deck."));
            _inspector.AddChild(new HSeparator());
            _inspector.AddChild(Label("Move your shopkeeper", 16)); _inspector.AddChild(Wrap("Click clear floor space to walk, or use I/J/K/L. Press F to follow her and 1/2/3 for different views.", 13));
            _inspector.AddChild(Button("Shelf deck · B", _game.CycleShelfLevel));
            _inspector.AddChild(Label("Restock displays", 16)); _inspector.AddChild(Wrap("Each visible object is one item. When a customer takes it, click its empty outline to send her for one replacement.", 13));
            _inspector.AddChild(Label("Serve customers", 16)); _inspector.AddChild(Wrap("Press C or choose Work at checkout to serve. Customers wait until you send her; she stays free for your other tasks.", 13));
            _inspector.AddChild(new HSeparator());
            var nameField = new LineEdit { Text = _game.State.StoreName, PlaceholderText = "Your store name", MaxLength = 32, Editable = _game.Editing };
            nameField.AddThemeFontSizeOverride("font_size", 15); _inspector.AddChild(nameField);
            nameField.TextSubmitted += text => { _game.Rename(text); nameField.ReleaseFocus(); };
            _inspector.AddChild(EditButton("Update store name", () => { _game.Rename(nameField.Text); nameField.ReleaseFocus(); }));
            _inspector.AddChild(Label("DESIGN PALETTE", 11, Accent)); Swatches();
            if (_game.Tool == "floor")
            {
                _inspector.AddChild(Label("Floor finish", 15));
                foreach (var (name, index) in new[] { ("Smoked oak · $8", 0), ("Pearl marble · $8", 1), ("Noir marble · $8", 2) })
                { var selected = index; var b = Button(name, () => _game.SetFloor(selected)); StyleButton(b, _game.FloorStyle == index); _inspector.AddChild(b); }
            }
            return;
        }
        _inspector.AddChild(Label(item.Product.Name, 20)); _inspector.AddChild(Wrap(item.Product.Description));
        var availability = _game.Navigation.HasEntrance && _game.Navigation.ViewProduct(_game.State, item, _game.Navigation.Entrance) != null;
        _inspector.AddChild(Label(item.ForSale ? (availability ? "●  FOR SALE · ACCESSIBLE" : "●  FOR SALE · BLOCKED") : "●  STORE FIXTURE", 11, availability ? new("42705a") : new("b96545")));
        if (item.ForSale && _game.State.Market != null) MarketPricing(item);
        _inspector.AddChild(new HSeparator());
        _inspector.AddChild(Label("FINISH", 11, Accent)); Swatches();
        var row = new GridContainer { Columns = 2 }; row.AddThemeConstantOverride("h_separation", 5); _inspector.AddChild(row);
        row.AddChild(EditButton("Move", _game.MoveSelected)); row.AddChild(EditButton("Rotate", _game.Rotate)); row.AddChild(EditButton("Copy", _game.DuplicateSelected));
        if (item.Kind is "checkout" or "stockroom" || item == _game.State.StarterTable && item == _game.Checkout)
        {
            _inspector.AddChild(Wrap(item.Kind switch
            {
                "checkout" => "Keep a clear route to both sides of the counter.",
                "table" => "This table doubles as your starting register and supply pickup.",
                _ => "Your shopkeeper collects one replacement here before carrying it to an empty spot."
            }, 13));
            if (item.Kind != "stockroom")
            {
                _inspector.AddChild(Button(item.CheckoutOpen ? "Close this register" : "Open this register", () => _game.Registers.SetOpen(item, !item.CheckoutOpen)));
                _inspector.AddChild(Button("Work at this register · C", () => _game.Keeper.ServeCheckout(item)));
            }
            _inspector.AddChild(EditButton("Remove fixture", _game.RemoveSelected));
            _inspector.AddChild(Button("Look closer", () => _game.Camera.ZoomTo(item.Position))); return;
        }
        _inspector.AddChild(EditButton(item.ForSale ? "Keep as store fixture" : "Mark for sale", _game.ToggleSale));
        _inspector.AddChild(new HSeparator());
        if (item.Used) _inspector.AddChild(Label("USED · AT COST", 16, Accent));
        if (_game.State.Market == null || !item.ForSale)
        {
            _inspector.AddChild(Label($"Shelf price    ${item.Price:N2}", 18));
            var prices = new HBoxContainer(); _inspector.AddChild(prices);
            foreach (var (text, value) in new[] { ("− $5", -5m), ("+ $5", 5m), ("+ $25", 25m) })
            { var amount = value; var b = EditButton(text, () => _game.ChangePrice(amount)); b.CustomMinimumSize = new(50, 34); b.AddThemeFontSizeOverride("font_size", 12); prices.AddChild(b); }
        }
        _inspector.AddChild(Wrap($"Unit cost ${item.UnitCost:N2} · Margin ${item.Price - item.UnitCost:N2}\nNext order ${NeighborhoodMarket.Quote(_game.State, item.Product):N2}", 12));
        _inspector.AddChild(Label(item.Stock == 1 ? "On display: 1 item" : "Empty display spot", 17));
        if (item.Stock == 0) _inspector.AddChild(Wrap("Click the empty outline in the shop to send your shopkeeper for one replacement.", 12));
        _inspector.AddChild(EditButton("Remove · recover 70% of stock cost", _game.RemoveSelected));
        _inspector.AddChild(Button("Look closer", () => _game.Camera.ZoomTo(item.Position)));
        if (!_game.Editing) _inspector.AddChild(Wrap("Close the store and let shoppers finish before moving merchandise.", 12));
    }
    private void MarketPricing(StoreItem item)
    {
        _inspector.AddChild(Label($"Shelf price    ${item.Price:N2}", 18));
        var priceEdit = new LineEdit { Text = item.Price.ToString("0.00"), Editable = !item.Used, MaxLength = 12, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        var priceRow = new HBoxContainer(); _inspector.AddChild(priceRow); priceRow.AddChild(priceEdit);
        void ApplyPrice(string price)
        {
            if (decimal.TryParse(price, System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.CurrentCulture, out var value))
                _game.SetPrice(value);
            else _game.Notify("Enter a numeric shelf price.");
        }
        priceEdit.TextSubmitted += ApplyPrice;
        priceEdit.AddThemeStyleboxOverride("normal", Box(new("ffffff")));
        priceEdit.AddThemeColorOverride("font_color", Ink);
        var set = Button("Set", () => ApplyPrice(priceEdit.Text)); set.Disabled = item.Used; priceRow.AddChild(set);
        if (NeighborhoodMarket.RivalPrice(_game.State, item.Product) != null && !item.Used)
            _inspector.AddChild(Button("Price 5% below rival", () =>
            {
                if (NeighborhoodMarket.RivalPrice(_game.State, item.Product) is { } rival)
                    _game.SetPrice(NeighborhoodMarket.RoundMoney(rival * .95m));
            }));
        _inspector.AddChild(Button("Product info", () => ShowProductInfo(item.Product, item)));
    }
    private Button EditButton(string text, Action action) { var b = Button(text, action); b.Disabled = !_game.Editing; return b; }
    private void Swatches()
    {
        var row = new GridContainer { Columns = 5 }; row.AddThemeConstantOverride("h_separation", 6); row.AddThemeConstantOverride("v_separation", 6); _inspector.AddChild(row);
        for (var i = 0; i < Catalog.Colors.Length; i++)
        {
            var index = i; var b = Button("", () => _game.SetColor(index), Catalog.ColorNames[i]); b.CustomMinimumSize = new(28, 29);
            var style = Box(new(Catalog.Colors[i]), 6); style.BorderColor = Accent; var active = (_game.Selected?.Color ?? _game.PaintColor) == i;
            style.SetBorderWidthAll(active ? 3 : 0); b.AddThemeStyleboxOverride("normal", style); row.AddChild(b);
        }
    }
    private void RefreshCustomer(Shopper shopper)
    {
        if (_customerMood == null || _chatCustomer == null || _offerCustomer == null) return;
        _customerMood.Text = shopper.Morale.Mood + " · " + (shopper.State switch
        {
            Shopper.Activity.Hesitating => "Considering a purchase",
            Shopper.Activity.WaitingForStock => "Waiting for stock",
            Shopper.Activity.Queueing => "Waiting to pay",
            Shopper.Activity.Paying => "At checkout",
            Shopper.Activity.Leaving or Shopper.Activity.Exiting => "Leaving",
            _ => "Shopping"
        });
        if (_customerConcern != null)
        {
            _customerConcern.Visible = shopper.AlertPriority > 0;
            _customerConcern.Text = shopper.ConcernDetail;
        }
        if (_helpCheckout != null) _helpCheckout.Visible = shopper.State == Shopper.Activity.Queueing;
        _chatCustomer.Disabled = !shopper.CanChatWithOwner;
        _offerCustomer.Disabled = !shopper.CanReceiveOffer;
    }

    private void UpdateCustomerAlert()
    {
        _alertedShopper = null;
        foreach (var shopper in _game.Shoppers)
            if (shopper.AlertPriority > (_alertedShopper?.AlertPriority ?? 0)) _alertedShopper = shopper;
        _customerAlert.Visible = _alertedShopper != null;
        if (_alertedShopper == null) return;
        _customerAlert.Text = _alertedShopper.CurrentConcern switch
        {
            Shopper.Concern.CheckoutWait => "Checkout wait · may leave  ›",
            Shopper.Concern.StockWait => "Stock wait · may leave  ›",
            _ => $"Customer · {_alertedShopper.ConcernLabel}  ›"
        };
        _customerAlert.TooltipText = _alertedShopper.ConcernDetail;
    }

    private void UpdateMorningButton(Button button)
    {
        var blocked = _game.MorningSkipBlocked;
        button.Disabled = blocked != null;
        button.TooltipText = blocked ?? "Advance to the next 7 AM and save · N";
    }

    public void RefreshStats()
    {
        if (_cash == null) return;
        RefreshNews();
        if (_game.SelectedShopper is { } shopper) RefreshCustomer(shopper);
        _sales.Visible = _game.State.Market != null;
        _refreshMarketDialog?.Invoke();
        _refreshStoreOverview?.Invoke();
        var sales = _game.State.Sales;
        var marketDay = StoreClock.CalendarDay(_game.State);
        if (marketDay != _lastMarketDay)
        {
            var changed = _lastMarketDay >= 0;
            _lastMarketDay = marketDay;
            if (changed && _game.State.Market != null && _game.Selected != null && _root.GetViewport().GuiGetFocusOwner() is not LineEdit)
                RefreshInspector();
        }
        if (sales != _lastSales) { _lastSales = sales; RefreshCatalog(); }
        _fullscreen.Text = _game.Preferences.Fullscreen ? "Windowed" : "Fullscreen";
        _stop.TooltipText = _game.Keeper.Status + "\nFinish the current customer or delivery, then stop. C resumes checkout.";
        _cash.Text = $"${_game.State.Cash:N0}"; _revenue.Text = $"${_game.State.DayRevenue:N0}";
        _day.Text = $"D{1 + StoreClock.CalendarDay(_game.State):00} {(_game.Open ? "OPEN" : "CLOSED")}  {StoreClock.Time(_game.State)}";
        _reputation.Text = $"Happy reputation · {StoreClock.Reputation(_game.State):P0}";
        var store = _game.State;
        _cash.TooltipText = $"Wages owed ${store.WagesPayable:N2} · rent owed ${store.RentPayable:N2} · training ${store.TrainingExpense:N2}\nSee Overview for profit and cash flow.";
        _open.Text = _game.Open ? "Close store" : _game.CanOpen ? "Open store  →" : "Finishing up…"; _open.Disabled = !_game.Open && !_game.CanOpen;
        _morning.Visible = !_game.Open;
        UpdateMorningButton(_morning);
        _status.Text = _game.Status;
        _detail.Text = _game.StatusDetail;
        _detail.Visible = _detail.Text.Length > 0;
        _detail.TooltipText = _status.TooltipText = _game.Status + (_detail.Visible ? "\n" + _detail.Text : "");
        UpdateCustomerAlert();
        if (_lastSpeed != _game.Speed)
        {
            for (var i = 0; i < _speed.Count; i++) StyleButton(_speed[i], _game.Speed == Speeds[i]);
            _pause.Text = _game.Speed == 0 ? "Resume" : "Pause";
            StyleButton(_pause, _game.Speed == 0);
            _lastSpeed = _game.Speed;
        }
    }
}
