// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using Godot;
using System.IO;

namespace BoomingStore;

/// <summary>Owns the editable store, transactional history, and settled trading ledger.</summary>
public partial class StoreGame : Node3D
{
    public StoreState State { get; private set; } = new();
    public ShopNavigation Navigation { get; } = new();
    internal CharacterCast Cast { get; } = new();
    public StoreCamera Camera { get; private set; } = null!;
    public StoreHud Hud { get; private set; } = null!;
    public CheckoutCoordinator Registers { get; private set; } = null!;
    public CatalogPictures Pictures { get; private set; } = null!;
    public GamePreferences Preferences { get; private set; } = new();
    public StoreAudio Audio { get; private set; } = null!;
    private Vector2I _windowedSize, _windowedPosition;
    internal string PreferencesPath => ProjectSettings.GlobalizePath(_automatedChecks ? "res://.godot/test-results/preferences.json" : "user://preferences.json");
    public CanvasLayer FloatingLabels { get; private set; } = null!;
    public StoreVisuals Visuals { get; private set; } = null!;
    public List<Shopper> Shoppers { get; } = [];
    public List<Shopper> Queue { get; } = [];
    public bool Open { get; private set; }
    public bool CanOpen => !Open && Shoppers.Count == 0;
    public bool Editing => CanOpen && Keeper?.Busy != true && Staff?.Busy != true;
    public Shopkeeper Keeper { get; private set; } = null!;
    public EmployeeManager Staff { get; private set; } = null!;
    public IEnumerable<PersonActor> People
    {
        get
        {
            foreach (var shopper in Shoppers) yield return shopper;
            if (Staff != null) foreach (var employee in Staff.Actors) yield return employee;
            if (Keeper != null) yield return Keeper.Actor;
        }
    }
    internal IEnumerable<PersonActor> SpeakingPeople => People.Concat(Showrooms.SelectMany(showroom => showroom.MovingArea));
    public const float SlowSpeed = .6f, MediumSpeed = 1f, FastSpeed = 2f;
    private float _resumeSpeed = SlowSpeed;
    public float Speed { get; private set; } = SlowSpeed;
    public bool CutWalls { get; private set; } = true;
    public string Tool { get; private set; } = "select";
    public string Category { get; set; } = "TVs";
    public int ShelfLevel { get; private set; }
    public void CycleShelfLevel() { ShelfLevel = (ShelfLevel + 1) % 3; _previewState = null; Notify($"Shelf deck {ShelfLevel + 1}", "B cycles lower / middle / upper decks while placing merchandise."); }
    public int PaintColor { get; private set; }
    public int FloorStyle { get; private set; }
    internal static readonly string[] FloorNames = ["Smoked oak", "Pearl marble", "Noir marble"];
    public StoreItem? Selected { get; private set; }
    public Shopper? SelectedShopper { get; private set; }
    public StoreItem? Checkout => State.Items.FirstOrDefault(i => i.Kind == "checkout" && !i.ForSale) ?? State.StarterTable;
    public string Status { get; private set; } = "Your shop, your way. Open the doors when you're ready.";
    public string StatusDetail { get; private set; } = "";
    public bool CanUndo => Editing && _history.CanUndoWithCash(State);
    public bool CanRedo => Editing && _history.CanRedoWithCash(State);
    private Node3D _layout = null!, _floors = null!, _walls = null!, _overlay = null!, _district = null!;
    private bool? _districtMarket;
    private readonly Dictionary<int, Node3D> _objects = [];
    private readonly Dictionary<int, float> _openCabinets = [];
    private readonly StoreHistory _history = new();
    private StoreTrading _trading = null!;
    private Product? _placing;
    private StoreItem? _ghost;
    private int _moving, _rotation;
    private Vector3? _wallStart;
    private float _hudTime, _lastYaw;
    private float _nextShopperChat;
    private readonly RandomNumberGenerator _shoppingRandom = new();
    private CustomerArrivals _arrivals = null!;
    private ulong _nextShopperId = 1;
    internal ulong AllocateShopperId() => _nextShopperId++;
    internal float NextShoppingRoll() => _shoppingRandom.Randf();
    private int _profile;
    private (Vector3? Point, int Rotation, int Color, int? Selected, string Tool, Vector3? WallStart, bool OverUi)? _previewState;
    private bool _previewValid, _closing, _floorGrid;
    internal string SavePath => ProjectSettings.GlobalizePath(_automatedChecks ?
        (_restartProbe ? "res://.godot/test-results/live-restart/store.json" : "res://.godot/test-results/store.json") : "user://store.json");
    private bool _automatedChecks = false;
    private bool _restartProbe;
    private bool _quitting;
    private double _autosaveSeconds;
#if DEBUG
    private const string ResumeProbe = "--verify-resume";
    private const string ResumeFixture = "--save-resume-fixture";
#endif

    public override void _Ready()
    {
        GetTree().AutoAcceptQuit = false;
        Visuals = new(); Visuals.Floor.NormalScale = .42f; Visuals.BuildSurroundings(this);
        _layout = Geometry.Group(this, "Layout"); _floors = Geometry.Group(this, "Floors");
        _walls = Geometry.Group(this, "Walls"); _overlay = Geometry.Group(this, "Placement");
        _district = Geometry.Group(this, "Neighborhood");
        Camera = new StoreCamera { Current = true }; AddChild(Camera);
        FloatingLabels = new CanvasLayer { Name = "FloatingLabels", Layer = 0 }; AddChild(FloatingLabels);
        Visuals.LabelLayer = FloatingLabels; Visuals.LabelCamera = Camera;
#if DEBUG
        _automatedChecks = OS.GetCmdlineUserArgs().Any(arg => arg is "--test" or "--preview-walk" or "--preview-owner" or
            "--preview-cast" or "--preview-arms" or "--preview-hair" or ResumeProbe or ResumeFixture);
        _restartProbe = OS.GetCmdlineUserArgs().Any(arg => arg is ResumeProbe or ResumeFixture);
#endif
        Preferences = _automatedChecks ? new() : GamePreferences.Load(PreferencesPath);
        Audio = new StoreAudio(); AddChild(Audio); Audio.Build(this);
        _arrivals = new CustomerArrivals(NextShoppingRoll);
        if (_automatedChecks) _shoppingRandom.Seed = 42; else _shoppingRandom.Randomize();
        if (Preferences.Fullscreen) SetFullscreen(true, false);
        Seed(); _trading = new(State); Registers = new CheckoutCoordinator(this);
        var loadOnStartup = !_automatedChecks;
#if DEBUG
        loadOnStartup |= OS.GetCmdlineUserArgs().Contains(ResumeProbe);
#endif
        var startup = loadOnStartup ? StorePersistence.Load(SavePath) : default;
        if (startup.State is { } loaded) SetLoadedState(loaded);
        if (State.MigratedFromStackedStock) EnsureSupplyCabinet();
        Rebuild();
        Keeper = new Shopkeeper(); AddChild(Keeper); Keeper.Build(this);
        Staff = new EmployeeManager(this); Staff.Bind();
        Pictures = new CatalogPictures(); AddChild(Pictures); Pictures.Build(Visuals);
        Rebuild(); Hud = new StoreHud(); AddChild(Hud); Hud.Build(this);
        RestoreLive(startup.State?.Live);
        if (startup.State != null && startup.Recovered) Notify("Recovered the previous save", "The latest save couldn't be read.");
        SetProcess(true);
#if DEBUG
        if (OS.GetCmdlineUserArgs().Contains("--preview-cast")) CallDeferred(nameof(ReviewCast));
        else if (OS.GetCmdlineUserArgs().Contains("--preview-hair")) CallDeferred(nameof(ReviewHair));
        else if (OS.GetCmdlineUserArgs().Contains("--preview-arms")) CallDeferred(nameof(ReviewArms));
        else if (OS.GetCmdlineUserArgs().Contains("--preview-owner")) CallDeferred(nameof(ReviewOwner));
        else if (OS.GetCmdlineUserArgs().Contains("--preview-walk")) CallDeferred(nameof(ReviewWalking));
        else if (OS.GetCmdlineUserArgs().Contains(ResumeFixture)) CallDeferred(nameof(WriteResumeFixture));
        else if (OS.GetCmdlineUserArgs().Contains(ResumeProbe)) CallDeferred(nameof(VerifyStartupResume));
        else if (_automatedChecks) CallDeferred(nameof(RunChecks));
#endif
    }
#if DEBUG
    private async void RunChecks() => await FoundationChecks.Run(this);
    private async void ReviewOwner() => await OwnerPreview.Run(this);
    private async void ReviewWalking() => await WalkingPreview.Run(this);
    private async void WriteResumeFixture() => await LiveResumeChecks.WriteFixture(this);
    private async void VerifyStartupResume() => await LiveResumeChecks.VerifyStartup(this);
    private async void ReviewCast() => await CharacterChecks.Preview(this);
    private async void ReviewHair() => await CharacterChecks.PreviewHair(this);
    private async void ReviewArms() => await ArmMotionChecks.Preview(this);
#endif
    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest && IsInsideTree()) _ = QuitCleanly();
    }
    public async Task QuitCleanly(int code = 0)
    {
        if (_quitting) return;
        if (!_automatedChecks && Hud != null && !Save(false)) return;
        _quitting = true; SetProcess(false); Keeper?.SetProcess(false);
        foreach (var actor in SpeakingPeople) { actor.SetProcess(false); actor.StopVoice(); }
        _district.ProcessMode = ProcessModeEnum.Disabled;
        Audio?.StopAll();
        PersonActor.DrainAppearancePreload();
        // Godot releases stopped playback on its audio thread; allow its fade-out to drain.
        await Task.Delay(200);
        if (IsInsideTree()) GetTree().Quit(code);
    }
    private void Seed(bool competition = true)
    {
        State = new() { KeeperX = 0, KeeperZ = 2.5f, Market = competition ? new MarketProgress() : null };
        for (var x = -State.HalfWidth; x < State.HalfWidth; x++)
        {
            State.Walls.Add(new() { X = x, Z = -State.HalfDepth, AlongX = true });
            State.Walls.Add(new() { X = x, Z = State.HalfDepth, AlongX = true, Kind = x is -1 or 0 ? "door" : "window" });
        }
        for (var z = -State.HalfDepth; z < State.HalfDepth; z++)
            foreach (var x in new[] { -State.HalfWidth, State.HalfWidth }) State.Walls.Add(new() { X = x, Z = z, Kind = z >= 1 ? "window" : "wall" });
        State.Cash = competition ? 5000 : 10000;
        if (competition) State.Items.Add(new() { Id = State.NextId++, Kind = "table", X = 0, Z = -1.2f, Price = Catalog.Get("table").Price });
    }
#if DEBUG
    internal void FurnishReviewStore()
    {
        Seed(false);
        StoreItem Add(string kind, float x, float z, int color = 0, int rotation = 0, int parent = 0)
        {
            var p = Catalog.Get(kind); var support = State.Items.FirstOrDefault(i => i.Id == parent);
            var item = new StoreItem { Id = State.NextId++, Kind = kind, X = x, Z = z, Y = support?.Product.Surface ?? 0,
                Color = color, Rotation = rotation, ParentId = parent, ForSale = p.Merchandise, Stock = 1, Price = p.Price };
            State.Items.Add(item); return item;
        }
        Add("checkout", -3.6f, -3, 2);
        Add("stockroom", -5.15f, -3.1f, 2);
        var table = Add("table", 0, .1f);
        Add("vase", -.62f, .1f, 1, parent: table.Id); Add("candle", 0, .1f, parent: table.Id); Add("books", .62f, .1f, 2, parent: table.Id);
        var table2 = Add("table", 2.4f, -2.7f);
        Add("bowl", 1.9f, -2.7f, 2, parent: table2.Id); Add("vase", 2.95f, -2.7f, parent: table2.Id);
        var shelf = Add("shelf", -5.15f, .2f, 2, 90);
        Add("candle", -5.15f, -.25f, 1, parent: shelf.Id); Add("books", -5.15f, .5f, 4, 90, shelf.Id);
        Add("rug", 3, 1.5f, 4); Add("chair", 3.3f, 1.5f, 2); Add("lamp", 4.45f, 1.1f);
        Add("plant", 4.7f, -3.7f, 1); Add("plant", -4.8f, 3.7f, 0);
        State.Cash = 9000;
        _trading = new(State); Rebuild(); Keeper.BindState();
    }
#endif
    private void EnsureSupplyCabinet()
    {
        if (State.Items.Any(i => i.Kind == "stockroom") || State.Items.Count >= 600) return;
        foreach (var point in Enumerable.Range(0, ShopNavigation.Width * ShopNavigation.Depth)
            .Select(i => ShopNavigation.Point(new(i % ShopNavigation.Width, i / ShopNavigation.Width)))
            .OrderBy(p => p.DistanceSquaredTo(new(-5.15f, 0, -3.1f))))
        {
            var item = new StoreItem { Id = State.NextId, Kind = "stockroom", X = point.X, Z = point.Z, Stock = 1, Price = 480, Color = 2 };
            if (!StoreLayout.CanPlace(State, item)) continue;
            State.NextId++; State.Items.Add(item); break;
        }
    }
    internal bool HasPersonalSpace(PersonActor actor, Vector3 point, float distance, bool includeDestinations = true) =>
        People.All(other => other == actor || other.Finished || other.Position.DistanceTo(point) >= distance &&
            (!includeDestinations || !other.IsWalking || other.Destination is not { } goal || goal.DistanceTo(point) >= distance));

    internal Vector3? ConversationSpot(Shopper shopper, PersonActor actor)
    {
        var facing = new Vector3(Mathf.Sin(shopper.Rotation.Y), 0, Mathf.Cos(shopper.Rotation.Y));
        foreach (var angle in new[] { 68f, -68f, 108f, -108f })
        {
            var point = shopper.Position + facing.Rotated(Vector3.Up, Mathf.DegToRad(angle)) * 1.13f;
            if (Navigation.IsSegmentClear(point, shopper.Position) && HasPersonalSpace(actor, point, .78f) &&
                Navigation.CanReach(actor.Position, point)) return point;
        }
        return null;
    }

    internal Vector3? RestockingSpot(StoreItem item, PersonActor actor)
    {
        var center = new Vector3(item.X, 0, item.Z);
        var half = item.Footprint / 2;
        var standOff = ShopNavigation.BlockingFootprint(State, item) ? ShopNavigation.Clearance + .09f : .20f;
        return Enumerable.Range(0, ShopNavigation.Width * ShopNavigation.Depth)
            .Select(index => ShopNavigation.Point(new(index % ShopNavigation.Width, index / ShopNavigation.Width)))
            .Where(point => point.DistanceTo(center) is >= .53f and <= 1.8f &&
                (Math.Abs(point.X - item.X) >= half.X + standOff || Math.Abs(point.Z - item.Z) >= half.Y + standOff))
            .Where(point => HasPersonalSpace(actor, point, .79f) && Navigation.CanReach(actor.Position, point))
            .OrderBy(point => point.DistanceSquaredTo(center) + .08f * point.DistanceSquaredTo(actor.Position))
            .Cast<Vector3?>().FirstOrDefault();
    }

    public void ClearEditHistory() => _history.Clear();
    public void StockChanged(StoreItem item)
    {
        if (item.Stock == 1 && State.NextKeeperCommand is { Kind: KeeperCommandKind.Restock } next && next.ItemId == item.Id)
            State.NextKeeperCommand = null;
        _history.Clear();
        if (ShopNavigation.BlockingFootprint(State, item)) Navigation.Rebuild(State);
        RefreshItem(item);
    }

    internal void RegisterChanged(StoreItem register)
    {
        _history.Clear();
        RefreshItem(register);
    }
    private static void Clear(Node parent)
    { foreach (var child in parent.GetChildren()) { parent.RemoveChild(child); child.QueueFree(); } }
    internal void Rebuild()
    {
        _appealMinute = -1;
        var market = State.Market != null;
        if (_districtMarket != market)
        {
            _districtMarket = market;
            Clear(_district);
            NeighborhoodVisuals.Build(_district, this);
            Camera.Home();
        }
        Clear(_layout); Clear(_floors); _objects.Clear(); _openCabinets.Clear();
        _floorGrid = Tool != "select" && Editing; Visuals.Floors(_floors, State, _floorGrid);
        foreach (var i in State.Items) _objects[i.Id] = Visuals.Item(_layout, i, counter: i == State.StarterTable && i == Checkout);
        RebuildWalls(); Navigation.Rebuild(State); UpdateOverlay(true);
        Hud?.RefreshInspector();
    }
    private void RefreshItem(StoreItem item)
    {
        _appealMinute = -1;
        if (_objects.Remove(item.Id, out var old)) { _layout.RemoveChild(old); old.QueueFree(); }
        _objects[item.Id] = Visuals.Item(_layout, item, counter: item == State.StarterTable && item == Checkout);
        UpdateOverlay(true); Hud?.RefreshInspector();
    }
    internal void UseCabinet(StoreItem source, float openAmount)
    {
        if (source.Kind == "stockroom") _openCabinets[source.Id] = openAmount;
    }
    private void UpdateCabinets(float dt)
    {
        foreach (var (id, open) in _openCabinets.ToArray())
        {
            if (!_objects.TryGetValue(id, out var node) || node.GetNodeOrNull<Node3D>("RightDoor") is not { } right)
            { _openCabinets.Remove(id); continue; }
            var angle = Mathf.MoveToward(right.Rotation.Y, open * 1.25f, dt * 3.3f);
            right.Rotation = new(0, angle, 0);
            if (node.GetNodeOrNull<Node3D>("LeftDoor") is { } left) left.Rotation = new(0, -angle * .63f, 0);
            if (open == 0 && angle == 0) _openCabinets.Remove(id);
        }
    }
    private void RebuildWalls()
    {
        Clear(_walls); _lastYaw = Camera.Yaw;
        foreach (var w in State.Walls)
        {
            var cut = CutWalls && (w.AlongX ? (Camera.Position.Z > 0 ? w.Z >= 0 : w.Z <= 0) : (Camera.Position.X > 0 ? w.X >= 0 : w.X <= 0));
            Visuals.Wall(_walls, w, cut);
        }
        if (State.Walls.Count(w => w.AlongX && w.Z == -State.HalfDepth && w.X >= -2 && w.X <= 1 && w.Kind == "wall") == 4 && (!CutWalls || Camera.Position.Z > 0))
        {
            Geometry.RoundedBox(_walls, "StoreSign", new(3.5f, .84f, .045f), new(0, 2.02f, -State.HalfDepth + .1f), Visuals.Dark, .025f);
            Geometry.Text(_walls, "StoreName", State.StoreName.ToUpperInvariant(), new(0, 2.13f, -State.HalfDepth + .135f), .0044f, new("e6d8b8"), 64);
            Geometry.Text(_walls, "StoreSubtitle", State.Market == null ? "E L E C T R O N I C S   /   H O M E   T E C H" : "H O M E   /   T E C H", new(0, 1.82f, -State.HalfDepth + .14f), .0013f, new("b8c4b5"), 40);
        }
    }
    public override void _Process(double delta)
    {
        if (Speed > 0 && (Open || State.Market != null))
            PersonActor.PreloadNextVisitor(Cast.NextVisitorAsset());
        if (Speed > 0) { _autosaveSeconds += delta; if (_autosaveSeconds >= 60) { _autosaveSeconds = 0; Save(false); } }
        if (Speed > 0)
        {
            var previousHour = State.WorldHours;
            State.WorldHours += Math.Min(delta, .1) * Speed / StoreClock.SecondsPerHour;
            NeighborhoodMarket.AdvanceRivals(State, previousHour);
            if (Open) NeighborhoodMarket.ObserveCompetition(State);
        }
        Visuals.UpdateLighting(StoreClock.Hour(State));
        ProcessReturns(); Staff.Tick((float)Math.Min(delta, .1) * Speed);
        if (Speed > 0)
        {
            var bills = CollectRent();
            if (bills > 0) Notify($"Rent · ${BuildingRent.DailyRate * bills:N0}", RentStatus());
        }
        Camera.OverUi = Hud.IsOverUi();
        if (_floorGrid != (Tool != "select" && Editing))
        { _floorGrid = Tool != "select" && Editing; Clear(_floors); Visuals.Floors(_floors, State, _floorGrid); }
        var dt = Mathf.Min((float)delta, .1f) * Speed;
        if (_openCabinets.Count > 0) UpdateCabinets(dt);
        Shoppers.RemoveAll(s =>
        {
            if (!s.Finished) return false;
            StoreClock.RecordDeparture(State, s.Morale.Mood);
            if (SelectedShopper == s) { SelectedShopper = null; Hud.RefreshInspector(); }
            s.ReleaseAppearance();
            s.QueueFree();
            return true;
        });
        if (dt > 0 && Shoppers.Count >= 2)
        {
            _nextShopperChat -= (float)Math.Min(delta, .1);
            if (_nextShopperChat <= 0)
            {
                _nextShopperChat = TalkAmongShoppers() ? 3f : .65f;
            }
        }
        if (Open)
        {
            State.TradingSeconds += dt;
            var entranceClear = Navigation.HasEntrance && People.All(s => s is not Shopper { State: Shopper.Activity.Arriving or Shopper.Activity.Exiting } && s.Position.DistanceTo(Navigation.Entrance) > .9f);
            if (_arrivals.Tick(dt, Shoppers.Count, entranceClear, StoreClock.Hour(State), StoreClock.Reputation(State), State.Market != null, MarketAppeal()))
            {
                var s = new Shopper(); AddChild(s); s.Build(this, _profile++); Shoppers.Add(s);
                Audio.Play(ShopSound.Door, Navigation.Entrance); Keeper.Welcome(s);
            }
        }
        if (_closing && Shoppers.Count == 0)
        {
            _closing = false; Notify($"Day {State.Day} complete", $"{State.DaySales} sales · Revenue ${State.DayRevenue:0} · Gross profit ${State.DayRevenue - State.DayCost:0}");
            Save(false); Hud.RefreshInspector();
        }
        if (Mathf.Abs(Mathf.Sin(Camera.Yaw) - Mathf.Sin(_lastYaw)) > .25f || Mathf.Abs(Mathf.Cos(Camera.Yaw) - Mathf.Cos(_lastYaw)) > .25f) RebuildWalls();
        UpdateOverlay();
        _hudTime += (float)delta; if (_hudTime > .15f) { Hud.RefreshStats(); _hudTime = 0; }
    }
    internal bool TalkAmongShoppers()
    {
        for (var i = 0; i < Shoppers.Count; i++)
        for (var j = i + 1; j < Shoppers.Count; j++)
        {
            var first = Shoppers[i];
            var second = Shoppers[j];
            var distance = first.Position.DistanceSquaredTo(second.Position);
            var matching = first.Choice != null && first.Choice == second.Choice;
            if (!first.BrowsingWithOthers || !second.BrowsingWithOthers || first.SocialCooldown > 0 || second.SocialCooldown > 0 ||
                first.HasSocialBeat || second.HasSocialBeat || distance is < .32f || distance > (matching ? 4.4f : 2.6f) ||
                !Navigation.IsSegmentClear(first.Position, second.Position)) continue;
            if (second.SocialInitiative > first.SocialInitiative) (first, second) = (second, first);
            first.SocialCooldown = 25 / first.SocialInitiative;
            second.SocialCooldown = 25 / second.SocialInitiative;
            first.React(PersonBeat.Chat, second.EyeFocus, VoiceLine.Browse);
            second.React(PersonBeat.Listen, first.EyeFocus, VoiceLine.Agree, .82f);
            return true;
        }
        return false;
    }
    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false } k)
        {
            if (k.Keycode == Key.F11 || k.Keycode == Key.Enter && k.AltPressed) { SetFullscreen(!Preferences.Fullscreen); return; }
            if (GetViewport().GuiGetFocusOwner() is LineEdit) return;
            if (k.Keycode == Key.Tab) { Hud.ToggleChrome(); return; }
            if (k.Keycode == Key.M) { Preferences.Muted = !Preferences.Muted; SavePreferences(); return; }
            switch (k.Keycode)
            {
                case Key.Escape: CancelTool(); return;
                case Key.R: Rotate(); return;
                case Key.B: CycleShelfLevel(); return;
                case Key.Delete: RemoveSelected(); return;
                case Key.Space: TogglePause(); return;
                case Key.Key4: SetSpeed(SlowSpeed); return;
                case Key.Key5: SetSpeed(MediumSpeed); return;
                case Key.Key6: SetSpeed(FastSpeed); return;
                case Key.Home: Camera.Home(); return;
                case Key.Key1: Camera.SetView(1); return;
                case Key.Key2: Camera.SetView(2); return;
                case Key.Key3: Camera.SetView(3); return;
                case Key.F: Camera.ToggleFollow(); return;
                case Key.C: Keeper.ServeCheckout(); return;
                case Key.N: SkipToMorning(); return;
                case Key.O: Hud.ShowStoreOverview(); return;
                case Key.I or Key.J or Key.K or Key.L: Keeper.MoveFromKey(k.Keycode); return;
                case Key.F5: Save(); return;
                case Key.F9: TryLoad(); return;
                case Key.F12: Capture(); return;
                case Key.Z when k.CtrlPressed: Undo(); return;
                case Key.Y when k.CtrlPressed: Redo(); return;
            }
        }
        if (e is not InputEventMouseButton { ButtonIndex: MouseButton.Left } m || Hud.IsOverUi()) return;
        var point = Camera.Ground(m.Position); if (point == null) return;
        if (Tool is "wall" or "window" or "door")
        {
            if (!Editing) { Notify("Close the store and let shoppers finish before building."); return; }
            if (m.Pressed) _wallStart = point;
            else if (_wallStart != null) { PaintWalls(_wallStart.Value, point.Value); _wallStart = null; }
            return;
        }
        if (!m.Pressed) return;
        if (_placing != null || _moving != 0) { Place(); return; }
        if (Tool == "floor") { PaintFloor(point.Value); return; }
        if (Tool == "erase") { EraseWall(point.Value); return; }
        var empty = State.Items.Where(i => i.ForSale && i.Stock == 0)
            .FirstOrDefault(i => Camera.UnprojectPosition(i.Position + Vector3.Up * .05f).DistanceTo(m.Position) < 22);
        var item = empty ?? Pick(m.Position);
        var shopper = PickShopper(m.Position, out var customerDepth);
        if (shopper != null && (item == null || customerDepth < PickDepth(item, m.Position)))
        {
            InspectShopper(shopper);
            return;
        }
        if (item is { Stock: 0, ForSale: true }) { Select(null); Keeper.Request(item); return; }
        if (item != null) Select(item);
        else { Select(null); Keeper.MoveTo(point.Value); }
    }
    public void Notify(string text, string detail = "") { Status = text; StatusDetail = detail; Hud?.RefreshStats(); }
    public void Rename(string name)
    {
        name = name.Trim(); if (!Editing || name.Length is < 1 or > 32 || name.Any(char.IsControl)) return;
        Remember(); State.StoreName = name; RebuildWalls(); Notify($"Welcome to {name}.");
    }
    public void TogglePause() => SetSpeed(Speed == 0 ? _resumeSpeed : 0);
    public void SetSpeed(float speed)
    {
        Speed = speed;
        if (speed > 0) _resumeSpeed = speed;
        Audio.SetPaused(speed == 0);
        Hud.RefreshStats();
    }
    public void SetFullscreen(bool fullscreen, bool save = true)
    {
        Preferences.Fullscreen = fullscreen;
        if (DisplayServer.GetName() != "headless")
        {
            if (fullscreen)
            {
                if (DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Windowed)
                { _windowedSize = DisplayServer.WindowGetSize(); _windowedPosition = DisplayServer.WindowGetPosition(); }
                DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
            }
            else
            {
                DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
                if (_windowedSize.X > 0) { DisplayServer.WindowSetSize(_windowedSize); DisplayServer.WindowSetPosition(_windowedPosition); }
            }
        }
        if (save) SavePreferences();
    }
    public void SavePreferences()
    {
        Audio.ApplyPreferences();
        try { Preferences.Save(PreferencesPath); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Notify("Couldn't save preferences", e.Message); }
        Hud?.RefreshStats();
    }
    public void ToggleWalls() { CutWalls = !CutWalls; RebuildWalls(); }
    public void SetFloor(int index) { FloorStyle = index; SetTool("floor"); }
    public void SetColor(int color)
    {
        PaintColor = color;
        if (Selected != null && Editing && _placing == null && _moving == 0)
        { Remember(); Selected.Color = color; RefreshItem(Selected); }
        _previewState = null; Hud.RefreshInspector();
    }
    public void SetTool(string tool)
    {
        if (!Editing && tool != "select") { Notify("Close the store and let shoppers finish before editing."); return; }
        CancelTool(); Tool = tool; _previewState = null;
        if (tool != "select") { Selected = null; SelectedShopper = null; }
        Hud.RefreshInspector();
        Notify(tool switch { "wall" => "Drag to draw walls · $25 per metre", "window" => "Drag to add windows · $45 per metre",
            "door" => "Drag to add doorways · $35 per metre", "floor" => $"{FloorNames[FloorStyle]} · Click a tile to apply for $8", "erase" => "Click near a wall to remove it", _ => "Select an object to make it yours." });
    }
    public void CancelTool()
    {
        _placing = null; _moving = 0; _ghost = null; _wallStart = null; Tool = "select"; _previewState = null;
        foreach (var obj in _objects.Values) obj.Visible = true;
        UpdateOverlay(true); Hud?.RefreshInspector();
    }
    public void BeginPlace(string kind)
    {
        if (!Editing) { Notify("Close the store and let shoppers finish before furnishing."); return; }
        CancelTool(); SelectedShopper = null; Selected = null; _placing = Catalog.Get(kind); Tool = "place";
        Notify($"Placing {_placing.Name}", "Click to place · R to rotate · Esc to cancel · Small objects snap onto displays"); Hud.RefreshInspector();
    }
    internal void InspectShopper(Shopper shopper)
    {
        if (!Shoppers.Contains(shopper) || shopper.Finished) return;
        CancelTool();
        Selected = null;
        SelectedShopper = shopper;
        Hud.RefreshInspector();
        UpdateOverlay(true);
    }
    public void Select(StoreItem? item) { CancelTool(); SelectedShopper = null; Selected = item; Hud.RefreshInspector(); UpdateOverlay(true); }
    public void MoveSelected()
    {
        if (!Editing || Selected == null) return;
        _moving = Selected.Id; _rotation = Selected.Rotation; Tool = "move"; _previewState = null;
        _objects[_moving].Visible = false;
        foreach (var i in State.Items.Where(i => i.ParentId == _moving)) _objects[i.Id].Visible = false;
        Notify("Move your object", "Click to confirm · R to rotate · Esc to cancel");
    }
    public void DuplicateSelected() { if (Selected == null || !Editing) return; PaintColor = Selected.Color; _rotation = Selected.Rotation; BeginPlace(Selected.Kind); }
    public void Rotate()
    {
        if (!Editing) return;
        if (_placing != null || _moving != 0) { _rotation = (_rotation + 90) % 360; _previewState = null; return; }
        if (Selected == null) return;
        var trial = Selected.Copy(); trial.Rotation = (trial.Rotation + 90) % 360;
        if (!StoreLayout.CanPlace(State, trial, Selected.Id)) { Notify("There isn't enough room to rotate here."); return; }
        Remember(); StoreLayout.MoveItem(State, Selected, trial); Rebuild();
    }
    private void UpdateOverlay(bool force = false)
    {
        if (_overlay == null || Camera == null) return;
        var point = Camera.Ground(GetViewport().GetMousePosition());
        Vector3? previewPoint = Editing && Tool != "select" && point is { } p0
            ? new Vector3(Mathf.Snapped(p0.X, .01f), 0, Mathf.Snapped(p0.Z, .01f)) : null;
        var key = (previewPoint, _rotation, PaintColor, Selected?.Id, Tool, _wallStart, Camera.OverUi);
        if (!force && key == _previewState) return; _previewState = key;
        Clear(_overlay);
        if (Selected != null && _moving == 0) Visuals.Selection(_overlay, Selected, "b78d4d");
        if (Camera.OverUi || point == null || !Editing) return;
        if (_placing != null || _moving != 0)
        {
            _ghost = _moving != 0 ? State.Items.First(i => i.Id == _moving).Copy() : new StoreItem { Kind = _placing!.Id, Color = PaintColor, ForSale = _placing.Merchandise, Stock = 1, Price = _placing.Price };
            var p = point.Value; _ghost.ParentId = 0; _ghost.Y = 0;
            if (_ghost.Product.Merchandise || _ghost.Kind is "vase" or "candle" or "books" or "bowl")
                foreach (var support in State.Items.Where(i => i.Product.Surface > 0 && i.Id != _moving))
                {
                    var levels = support.Product.Levels ?? [support.Product.Surface];
                    var surface = levels[Math.Min(ShelfLevel, levels.Length - 1)];
                    var surfacePoint = Camera.Ground(GetViewport().GetMousePosition(), surface);
                    if (surfacePoint == null) continue;
                    var h = support.Footprint / 2;
                    if (Mathf.Abs(surfacePoint.Value.X - support.X) < h.X && Mathf.Abs(surfacePoint.Value.Z - support.Z) < h.Y)
                    { p = surfacePoint.Value; _ghost.Y = surface; _ghost.ParentId = support.Id; break; }
                }
            var snap = _ghost.ParentId != 0 ? .1f : .25f;
            _ghost.X = Mathf.Snapped(p.X, snap); _ghost.Z = Mathf.Snapped(p.Z, snap); _ghost.Rotation = _rotation;
            _previewValid = StoreLayout.CanPlace(State, _ghost, _moving);
            Visuals.Item(_overlay, _ghost, true); Visuals.Selection(_overlay, _ghost, _previewValid ? "60b58a" : "dc6f55");
        }
        else if (Tool is "wall" or "window" or "door")
            foreach (var wall in WallStroke(_wallStart ?? point.Value, point.Value))
            {
                var preview = Visuals.Wall(_overlay, wall, false);
                foreach (var m in preview.GetChildren().OfType<GeometryInstance3D>()) m.Transparency = .5f;
            }
        else if (Tool == "floor" && InLot(point.Value))
        {
            var p = point.Value;
            Geometry.Box(_overlay, "PaintTile", new(.98f, .012f, .98f), new(Mathf.Floor(p.X) + .5f, .01f, Mathf.Floor(p.Z) + .5f), Visuals.Color(2));
        }
    }
    private bool InLot(Vector3 p) => p.X >= -State.HalfWidth && p.X < State.HalfWidth && p.Z >= -State.HalfDepth && p.Z < State.HalfDepth;
    private void Place()
    {
        UpdateOverlay(true);
        if (_ghost == null || !_previewValid) { Notify("This object needs a clear space inside the store."); return; }
        var price = _moving != 0 ? 0 : NeighborhoodMarket.Quote(State, _ghost.Product) * _ghost.Stock;
        if (State.Cash < price) { Notify("You don't have enough cash for that purchase."); return; }
        Remember();
        if (_moving != 0)
        { var item = State.Items.First(i => i.Id == _moving); StoreLayout.MoveItem(State, item, _ghost); Selected = item; _moving = 0; Tool = "select"; }
        else
        {
            var item = _ghost.Copy();
            item.Id = State.NextId++;
            if (item.Stock > 0) item.PaidCost = price;
            if (item.Kind == "checkout" && State.StarterTable is { } table && Checkout == table)
            {
                Keeper.Cancel();
                State.KeeperRegisterId = 0;
            }
            State.Items.Add(item);
            Staff.LayoutChanged();
            ChargeLayout(price, item.Product.Merchandise);
        }
        Rebuild(); Notify(price > 0 ? $"Added {_ghost.Product.Name} · ${price:0}" : "Layout updated");
    }
    public void RemoveSelected()
    {
        if (!Editing || Selected == null) return;
        var removed = State.Items.Where(i => i.Id == Selected.Id || i.ParentId == Selected.Id).ToArray();
        var refund = decimal.Round(removed.Sum(item => item.UnitCost * item.Stock) * .7m, 0);
        var remainingRecovery = refund;
        Remember();
        var today = State.RecordToday();
        var lastStocked = Array.FindLastIndex(removed, item => item.Stock > 0);
        for (var index = 0; index < removed.Length; index++)
        {
            var item = removed[index];
            var stockCost = item.UnitCost * item.Stock;
            var recovery = index == lastStocked ? remainingRecovery : Math.Min(remainingRecovery, NeighborhoodMarket.RoundMoney(stockCost * .7m));
            remainingRecovery -= recovery;
            var buffered = State.Returns.Where(unit => unit.ItemId == item.Id).Sum(unit => unit.PaidCost ?? item.Product.Cost);
            var bufferedRecovery = buffered * .7m;
            refund += bufferedRecovery;
            if (item.Product.Merchandise)
            {
                today.StockRecoveries += recovery + bufferedRecovery;
                today.StockWriteOff += Math.Max(0, stockCost + buffered - recovery - bufferedRecovery);
            }
            else today.FixtureRecoveries += recovery + bufferedRecovery;
            State.Returns.RemoveAll(unit => unit.ItemId == item.Id);
            State.Items.Remove(item);
        }
        if (!State.Items.Any(item => item.Id == State.KeeperRegisterId)) State.KeeperRegisterId = 0;
        Staff.LayoutChanged();
        State.Cash += refund;
        Selected = null; CancelTool(); Rebuild();
        Notify($"Removed object and supported items · ${refund:N2} recovered");
    }

    private void ChargeLayout(decimal cost, bool merchandise = false)
    {
        if (cost == 0) return;
        State.Cash -= cost;
        var today = State.RecordToday();
        if (merchandise) today.Merchandise += cost;
        else today.Build += cost;
    }

    public void ToggleSale()
    {
        if (!Editing || Selected == null) return;
        if (Selected == State.StarterTable || Selected.Kind is "checkout" or "stockroom" || Selected.Stock == 0 || State.Items.Any(i => i.ParentId == Selected.Id))
        { Notify("Keep the checkout and occupied displays as store fixtures."); return; }
        Remember(); Selected.ForSale = !Selected.ForSale; RefreshItem(Selected);
    }
    public void ChangePrice(decimal amount)
    { if (Editing && Selected != null) SetPrice(Selected.Price + amount); }
    private List<StoreWall> WallStroke(Vector3 a, Vector3 b)
    {
        var along = Mathf.Abs(a.X - b.X) >= Mathf.Abs(a.Z - b.Z);
        var fixedAxis = Mathf.RoundToInt(along ? a.Z : a.X);
        fixedAxis = Mathf.Clamp(fixedAxis, along ? -State.HalfDepth : -State.HalfWidth, along ? State.HalfDepth : State.HalfWidth);
        var start = Mathf.Clamp(Mathf.FloorToInt(along ? a.X : a.Z), along ? -State.HalfWidth : -State.HalfDepth, along ? State.HalfWidth - 1 : State.HalfDepth - 1);
        var end = Mathf.Clamp(Mathf.FloorToInt(along ? b.X : b.Z), along ? -State.HalfWidth : -State.HalfDepth, along ? State.HalfWidth - 1 : State.HalfDepth - 1);
        var result = new List<StoreWall>();
        for (var n = Math.Min(start, end); n <= Math.Max(start, end); n++)
            result.Add(new() { X = along ? n : fixedAxis, Z = along ? fixedAxis : n, AlongX = along, Kind = Tool, Color = PaintColor });
        return result;
    }
    private void PaintWalls(Vector3 a, Vector3 b)
    {
        if (!InLot(a) && !(Mathf.Abs(a.X) <= State.HalfWidth + .2f && Mathf.Abs(a.Z) <= State.HalfDepth + .2f)) return;
        var walls = WallStroke(a, b);
        foreach (var w in walls)
            foreach (var i in State.Items.Where(i => i.Blocks))
            {
                var h = i.Footprint / 2;
                if (w.AlongX ? Mathf.Abs(i.Z - w.Z) < h.Y && i.X + h.X > w.X && i.X - h.X < w.X + 1
                    : Mathf.Abs(i.X - w.X) < h.X && i.Z + h.Y > w.Z && i.Z - h.Y < w.Z + 1)
                { Notify("Move the furniture clear of the new wall first."); return; }
            }
        var changed = walls.Where(w => !State.Walls.Any(old => old.Key == w.Key && old.Kind == w.Kind && old.Color == w.Color)).ToArray();
        var cost = changed.Length * (Tool == "wall" ? 25 : Tool == "window" ? 45 : 35);
        if (cost == 0) return;
        if (State.Cash < cost) { Notify("Not enough cash to build this section."); return; }
        Remember(); foreach (var w in changed) { State.Walls.RemoveAll(old => old.Key == w.Key); State.Walls.Add(w); }
        ChargeLayout(cost); Rebuild(); Notify($"Built {changed.Length} metre(s) · ${cost}");
    }
    private void PaintFloor(Vector3 p)
    {
        if (!Editing || !InLot(p)) return;
        var tile = ((int)Mathf.Floor(p.Z) + 5) * 12 + (int)Mathf.Floor(p.X) + 6;
        if (State.Floors[tile] == FloorStyle || State.Cash < 8) return;
        Remember(); State.Floors[tile] = FloorStyle; ChargeLayout(8); Rebuild();
    }
    private void EraseWall(Vector3 p)
    {
        if (!Editing) return;
        var w = State.Walls.OrderBy(w => p.DistanceSquaredTo(new(w.X + (w.AlongX ? .5f : 0), 0, w.Z + (w.AlongX ? 0 : .5f)))).FirstOrDefault();
        if (w == null || p.DistanceTo(new(w.X + (w.AlongX ? .5f : 0), 0, w.Z + (w.AlongX ? 0 : .5f))) > .8f) return;
        Remember(); State.Walls.Remove(w); Rebuild(); Notify("Removed wall section");
    }
    private void Remember() => _history.Record(State);
    public void Undo() => RestoreHistory(false);
    public void Redo() => RestoreHistory(true);
    private void RestoreHistory(bool redo)
    {
        if (redo ? !CanRedo : !CanUndo)
        {
            if (Editing && (redo ? _history.CanRedo : _history.CanUndo)) Notify("Not enough cash to restore that layout after wages and rent.");
            return;
        }
        var keeperPosition = Keeper.Actor.Position;
        State = redo ? _history.Redo(State) : _history.Undo(State);
        State.KeeperX = keeperPosition.X; State.KeeperZ = keeperPosition.Z;
        _trading = new(State); Selected = null; CancelTool(); Rebuild(); Keeper.BindState(); Staff.Bind(); Notify(redo ? "Redid last edit" : "Undid last edit");
    }
    public string? MorningSkipBlocked => Open ? "Close the store first." :
        !CanOpen || _closing ? "Wait for the last customers to leave." :
        State.Employees.Any(employee => employee.Summoned) ? "Clock out all staff from the Staff menu." :
        Keeper.Busy ? "Let the owner finish restocking." :
        StoreClock.AtMorningOpening(State) ? "It's already 7:00 AM." : null;

    public bool SkipToMorning()
    {
        if (MorningSkipBlocked is { } blocked)
        {
            Notify(blocked);
            return false;
        }

        var previousHour = State.WorldHours;
        State.WorldHours = StoreClock.NextMorning(State);
        NeighborhoodMarket.AdvanceRivals(State, previousHour, simulateSkippedHours: true);
        foreach (var building in _district.GetChildren())
            foreach (var showroom in building.GetChildren().OfType<RivalShowroom>()) showroom.ResetAfterTimeSkip();
        Visuals.UpdateLighting(StoreClock.Hour(State));
        var bills = CollectRent();
        _autosaveSeconds = 0;
        if (Save(false)) Notify($"Day {1 + StoreClock.CalendarDay(State)} · 7:00 AM",
            bills > 0 ? RentStatus() : "The store is ready to open.");
        Hud.RefreshInspector();
        return true;
    }

    private int CollectRent()
    {
        var bills = BuildingRent.BillCompletedDays(State);
        BuildingRent.PayArrears(State);
        return bills;
    }

    private string RentStatus() => State.RentPayable > 0
        ? $"${State.RentPayable:N2} outstanding. Rent is paid when cash becomes available."
        : "Daily building rent paid. See Overview for the breakdown.";

    public void ToggleOpen()
    {
        if (Open)
        { Open = false; _closing = true; if (Speed == 0) TogglePause(); Notify("Closing time", "No new arrivals. Press C when you want to serve the remaining line."); return; }
        if (!CanOpen) { Notify("Your last shoppers are still finishing up."); return; }
        Navigation.Rebuild(State);
        if (!Navigation.HasEntrance) { Notify("Add an accessible doorway or gap in an exterior wall."); return; }
        if (Checkout == null || State.Items.Count(i => i.Kind == "checkout") > 2)
        { Notify("Place one or two checkout counters, kept as fixtures."); return; }
        if (!Registers.Registers.Any(r => Navigation.Path(Navigation.Entrance, CheckoutCoordinator.LineSpot(r, 0)) != null))
        { Notify("The checkout is blocked. Leave a clear route from the entrance."); return; }
        if (!Registers.Registers.Any(r => Navigation.CanReach(Keeper.Actor.Position, CheckoutCoordinator.StaffSpot(r))))
        { Notify("Leave a clear route behind the counter so she can serve customers."); return; }
        var available = State.Items.Where(i => i.ForSale && i.Stock > 0).ToArray();
        var reachable = available.Count(i => Navigation.ViewProduct(State, i, Navigation.Entrance) != null);
        if (reachable == 0) { Notify("Stock at least one accessible object marked for sale."); return; }
        CancelTool(); Selected = null; _history.Clear();
        State.Day++; State.DayWages = 0; State.DayRevenue = 0; State.DayCost = 0; State.DaySales = 0; State.TradingSeconds = 0;
        _trading = new(State); Open = true; _arrivals.Reset(); if (Speed == 0) TogglePause();
        Notify($"Day {State.Day} · Open for business", reachable < available.Length ? $"{available.Length - reachable} product(s) cannot be reached. Review the layout after closing." : "Customers are on their way. Prices influence their buying decisions."); Hud.RefreshInspector();
    }
    public void Abandon(Shopper shopper)
    { shopper.HasBasket = false; _trading.Cancel(shopper.VisitId, true); Queue.Remove(shopper); Registers.RefreshRoutes(); ProcessReturns(); Notify("Customer left disappointed", "Their item returns at wholesale cost with no profit."); }
    private void ProcessReturns()
    {
        if (State.Returns.Count == 0) return;
        foreach (var item in _trading.ProcessReturns(item => ShopNavigation.HasRoomFor(State, item, People))) StockChanged(item);
    }
    public int Reserved(StoreItem item) => _trading?.Reserved(item) ?? 0;
    public int CartCount(Shopper shopper) => _trading.CartCount(shopper.VisitId);
    public decimal CartValue(Shopper shopper) => _trading.CartValue(shopper.VisitId);
    public bool TakeItem(Shopper shopper, StoreItem item)
    {
        if (!_trading.TryReserve(shopper.VisitId, item, shopper.PriceFor(item))) return false;
        shopper.AcceptedOffer(item);
        shopper.HasBasket = true; StockChanged(item); return true;
    }
    internal bool TryDiscountCart(Shopper shopper) => _trading.TryApplyCourtesyOffer(shopper.VisitId);
    public bool JoinQueue(Shopper shopper)
    {
        if (CartCount(shopper) == 0 && (shopper.Choice == null || !TakeItem(shopper, shopper.Choice))) return false;
        if (!Queue.Contains(shopper)) { Queue.Add(shopper); Registers.Assign(shopper); } return true;
    }
    public void LeaveQueue(Shopper shopper)
    {
        shopper.HasBasket = false;
        if (Queue.Remove(shopper)) Registers.RefreshRoutes();
        _trading?.Cancel(shopper.VisitId);
        if (_trading != null) ProcessReturns();
    }
    public Vector3 QueueSpot(int index)
    {
        if (Checkout == null) return Navigation.Entrance;
        return CheckoutCoordinator.LineSpot(Checkout, index);
    }
    public Vector3 QueueSpot(Shopper shopper) => Registers.Spot(shopper);
    public StoreItem? RegisterFor(Shopper shopper) => Registers.Find(shopper.RegisterId);
    public Vector3? CashierSpot => (Registers.Find(State.KeeperRegisterId) ?? Checkout) is { } counter ? CheckoutCoordinator.StaffSpot(counter) : null;
    public bool CanServe(Shopper shopper) => Keeper.CanServe(shopper) || Staff.CanServe(shopper);
    internal bool HoldsServicePosition(PersonActor actor) => Keeper != null && actor == Keeper.Actor ?
        Keeper.HoldsServicePosition : Staff?.HoldsServicePosition(actor) == true;
    public void BeginPayment(Shopper shopper)
    {
        var actor = Keeper.CanServe(shopper) ? Keeper.Actor : Staff.CashierFor(shopper);
        actor?.React(PersonBeat.Chat, shopper.Position + Vector3.Up * 1.4f, VoiceLine.Agree);
        shopper.React(PersonBeat.Chat, actor?.Position + Vector3.Up * 1.4f, VoiceLine.Agree, .65f);
    }
    public bool CompleteSale(Shopper shopper)
    {
        if (!CanServe(shopper)) return false;
        var receipt = _trading.Checkout(shopper.VisitId);
        if (receipt == null) return false;
        var price = receipt.Price;
        Payroll.PayArrears(State);
        BuildingRent.PayArrears(State);
        _history.Clear();
        Audio.Play(ShopSound.Checkout, RegisterFor(shopper)!.Position);
        var cashier = Keeper.CanServe(shopper) ? Keeper.Actor : Staff.CashierFor(shopper);
        cashier?.React(PersonBeat.Thanks, shopper.Position + Vector3.Up, VoiceLine.Thanks); shopper.React(PersonBeat.Thanks, cashier?.Position + Vector3.Up, VoiceLine.Thanks);
        Notify($"Sold {receipt.Lines.Count} item(s) · ${price:0}", $"${price - receipt.Cost:0} gross profit · whole basket checked out"); Hud.RefreshInspector(); return true;
    }
    public bool Save(bool announce = true)
    {
        try
        {
            Keeper.SyncPosition(); Staff.Sync();
            State.WasOpen = Open; State.OwnerWorkingCheckout = Keeper.OperatingRegisterId != 0;
            State.Live = CaptureLive();
            try { StorePersistence.Save(SavePath, State); }
            finally { State.Live = null; }
            if (announce) Notify("Store saved", "Shoppers, baskets, checkout lines and work in progress are saved.");
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
        { Notify("Couldn't save the store", ex.Message); return false; }
    }
    public void NewStore() => StartNewStore(true);
    private void StartNewStore(bool competition)
    {
        if (!_automatedChecks && !ArchiveCurrent()) return;
        Seed(competition); _resumeSpeed = SlowSpeed; _autosaveSeconds = 0; ApplyLoaded(State);
        if (competition) Notify("Your neighborhood shop", "$5,000 · compare prices in the catalog, then try a TV or sofa.");
    }
#if DEBUG
    internal void NewReviewStore() => StartNewStore(false);
#endif
    public void SetPrice(decimal price)
    {
        if (Selected is not { Used: false } item || !Editing && (State.Market == null || !item.ForSale)) return;
        var shelfPrice = NeighborhoodMarket.RoundMoney(Math.Clamp(price, 1, 99999));
        if (shelfPrice == item.Price) return;
        if (Editing) Remember();
        item.Price = shelfPrice;
        RefreshItem(item);
    }
    private long _appealMinute = -1;
    private double _appeal = 1;
    private double MarketAppeal()
    {
        if (State.Market is not { } market) return 1;
        var minute = (long)(State.WorldHours * 60);
        if (minute == _appealMinute) return _appeal;
        _appealMinute = minute;
        var best = .65;
        foreach (var item in State.Items)
        {
            if (!item.ForSale || item.Stock == 0) continue;
            var offer = NeighborhoodMarket.RivalPrice(market, item.Product);
            if (offer == null) best = Math.Max(best, 1.05);
            else if (item.Price <= offer) best = Math.Max(best, 1 + (double)Math.Min(.25m, 1 - item.Price / offer.Value));
        }
        return _appeal = best;
    }
    private bool ArchiveCurrent()
    {
        if (!Save(false)) return false;
        try { StorePersistence.Archive(SavePath); return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { Notify("Could not archive this store", ex.Message); return false; }
    }
    public string[] Archives()
    {
        var folder = Path.Combine(Path.GetDirectoryName(SavePath)!, "archives");
        try { return Directory.Exists(folder) ? Directory.GetFiles(folder, "store-*.json").OrderDescending().Take(10).ToArray() : []; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Notify("Could not read archives", ex.Message); return []; }
    }
    public void RestoreArchive(string path)
    {
        if (!Archives().Contains(path, StringComparer.Ordinal)) return;
        var loaded = StorePersistence.Load(path); if (loaded.State == null) { Notify("Archive is invalid"); return; }
        if (!ArchiveCurrent()) return;
        ApplyLoaded(loaded.State); Save(false); Notify("Archived store restored");
    }
    public void TryLoad(bool announce = true)
    {
        var loaded = StorePersistence.Load(SavePath);
        if (loaded.State == null)
        {
            if (announce) Notify("Couldn't load a valid save", "Your current store has been kept.");
            return;
        }
        ApplyLoaded(loaded.State);
        if (loaded.Recovered) Notify("Recovered the previous save", "The latest save couldn't be read.");
        else if (announce) Notify("Store loaded", _restoredLive ?
            "Resumed the saved shop." : "Loaded the store layout, stock and finances.");
    }
    private void ApplyLoaded(StoreState loaded)
    {
        _districtMarket = null;
        foreach (var s in Shoppers) { s.ReleaseAppearance(); s.StopVoice(); s.SetProcess(false); s.QueueFree(); }
        Shoppers.Clear(); Queue.Clear(); _nextShopperChat = 0;
        SetLoadedState(loaded);
        if (Hud != null)
        {
            if (State.MigratedFromStackedStock) EnsureSupplyCabinet();
            CancelTool(); Rebuild(); Keeper.BindState(); Staff.Bind(); RestoreLive(loaded.Live);
            if (!_restoredLive) ProcessReturns();
            Hud.RefreshCatalog();
        }
    }
    private void SetLoadedState(StoreState loaded)
    {
        State = loaded; _trading = new(State); Open = loaded.WasOpen;
        _closing = false; _autosaveSeconds = 0; Speed = _resumeSpeed;
        _arrivals.Reset(); _profile = 0; _nextShopperId = 1; Cast.VisitorCursor = 0;
        _nextShopperChat = 0;
        Selected = null; SelectedShopper = null; _history.Clear();
    }

    private IEnumerable<RivalShowroom> Showrooms => _district.GetChildren()
        .SelectMany(building => building.GetChildren().OfType<RivalShowroom>());
    private bool _restoredLive;
    private LiveStoreSave CaptureLive()
    {
        var shoppers = Shoppers.Select(shopper => shopper.Capture(_trading.CaptureCart(shopper.VisitId))).ToArray();
        var ids = shoppers.Select(shopper => shopper.Id).ToHashSet();
        if (State.NextKeeperCommand is { TargetsShopper: true } command && !ids.Contains(command.ShopperId))
            State.NextKeeperCommand = null;
        return new(Speed, _resumeSpeed, _closing, _profile, _nextShopperId, Cast.VisitorCursor, _shoppingRandom.State,
            _arrivals.Remaining, _nextShopperChat, Camera.Capture(), Hud.Compact, CutWalls, Selected?.Id ?? 0,
            SelectedShopper?.VisitId ?? 0, shoppers, Queue.Select(shopper => shopper.VisitId).ToArray(), Keeper.Capture(),
            Staff.Capture(ids), Staff.CaptureDelays(), Showrooms.Select(showroom => showroom.Capture()).ToArray(),
            _openCabinets.Select(entry => new CabinetSave(entry.Key, entry.Value,
                _objects.GetValueOrDefault(entry.Key)?.GetNodeOrNull<Node3D>("RightDoor")?.Rotation.Y ?? 0)).ToArray(),
            _history.Capture(), new BuildSave(Tool, Category, PaintColor, FloorStyle, ShelfLevel, _placing?.Id, _moving,
                _rotation, SavePoint.Of(_wallStart)));
    }
    private void RestoreLive(LiveStoreSave? saved)
    {
        State.Live = null; _restoredLive = saved != null;
        if (saved == null) { Audio.SetPaused(false); return; }
        _profile = saved.Profile; _nextShopperId = saved.NextShopperId;
        _shoppingRandom.State = saved.RandomState; Cast.VisitorCursor = saved.CastCursor;
        _arrivals.Remaining = saved.ArrivalTime; _nextShopperChat = saved.ShopperChat; _closing = saved.Closing;
        var items = State.Items.ToDictionary(item => item.Id);
        var shoppers = new Dictionary<ulong, Shopper>();
        foreach (var entry in saved.Shoppers)
        {
            var shopper = new Shopper(); AddChild(shopper); shopper.Restore(this, entry, items);
            Shoppers.Add(shopper); shoppers.Add(entry.Id, shopper);
            _trading.RestoreCart(entry.Id, entry.Cart, items);
        }
        foreach (var id in saved.Queue) Queue.Add(shoppers[id]);
        Keeper.Restore(saved.Owner, shoppers);
        Staff.Restore(saved.Staff, saved.StaffDelays, shoppers);
        foreach (var showroom in Showrooms)
            showroom.Restore(saved.Rivals.Single(rival => rival.Store == showroom.Store));
        var actors = People.ToDictionary(actor => actor.AppearanceId);
        Keeper.Actor.RestoreYield(saved.Owner.Actor, actors);
        foreach (var entry in saved.Shoppers) shoppers[entry.Id].RestoreYield(entry.Actor, actors);
        foreach (var entry in saved.Staff) actors[entry.Appearance].RestoreYield(entry.Actor, actors);
        foreach (var cabinet in saved.Cabinets)
        {
            _openCabinets[cabinet.ItemId] = cabinet.Target;
            var node = _objects[cabinet.ItemId];
            if (node.GetNodeOrNull<Node3D>("RightDoor") is { } right) right.Rotation = new(0, cabinet.Angle, 0);
            if (node.GetNodeOrNull<Node3D>("LeftDoor") is { } left) left.Rotation = new(0, -cabinet.Angle * .63f, 0);
        }
        Selected = items.GetValueOrDefault(saved.SelectedItem);
        SelectedShopper = shoppers.GetValueOrDefault(saved.SelectedShopper);
        if (saved.History is { } history) _history.Restore(history);
        if (saved.Build is { } build)
        {
            Tool = build.Tool; Category = build.Category; PaintColor = build.Color; FloorStyle = build.Floor; ShelfLevel = build.Shelf;
            _placing = build.Placing == null ? null : Catalog.Get(build.Placing);
            _moving = build.Moving; _rotation = build.Rotation; _wallStart = build.WallStart?.Value;
            if (_moving != 0)
            {
                _objects[_moving].Hide();
                foreach (var item in State.Items.Where(item => item.ParentId == _moving)) _objects[item.Id].Hide();
            }
        }
        CutWalls = saved.CutWalls; Camera.Restore(saved.Camera); RebuildWalls(); UpdateOverlay(true);
        Hud.RestoreChrome(saved.Compact);
        _resumeSpeed = saved.ResumeSpeed; SetSpeed(saved.Speed);
        Hud.RefreshInspector();
    }
    private Shopper? PickShopper(Vector2 screen, out float nearest)
    {
        var from = Camera.ProjectRayOrigin(screen);
        var ray = Camera.ProjectRayNormal(screen);
        Shopper? picked = null;
        nearest = float.PositiveInfinity;
        foreach (var shopper in Shoppers)
        {
            if (shopper.Finished) continue;
            // A short stack of hit spheres covers the body without stealing clicks on the floor.
            foreach (var height in new[] { .44f, .94f, 1.43f })
            {
                var center = shopper.GlobalPosition + Vector3.Up * height;
                var t = (center - from).Dot(ray);
                if (t <= 0 || t >= nearest || (from + ray * t).DistanceSquaredTo(center) > .075f) continue;
                picked = shopper; nearest = t;
            }
        }
        return picked;
    }
    private StoreItem? Pick(Vector2 screen)
    {
        StoreItem? selected = null;
        var nearest = float.PositiveInfinity;
        foreach (var item in State.Items)
        {
            var depth = PickDepth(item, screen);
            if (!float.IsFinite(depth)) continue;
            if (selected?.Id == item.ParentId || depth < nearest && selected?.ParentId != item.Id)
            { nearest = depth; selected = item; }
        }
        return selected;
    }

    private float PickDepth(StoreItem item, Vector2 screen)
    {
        var origin = Camera.ProjectRayOrigin(screen);
        var direction = Camera.ProjectRayNormal(screen);
        var height = item.Kind switch
        {
            "shelf" => 2.2f, "lamp" or "plant" => 1.8f, "chair" => 1.1f, "vase" => .53f,
            "rug" => .03f, "books" or "candle" or "bowl" => .23f, _ => item.Product.Surface > 0 ? item.Product.Surface : 1.1f
        };
        if (item.Product.Electronics || item.Product.Levels != null) height = item.Product.Height;
        if (item.Stock == 0) height = .12f;
        var size = item.Footprint + (item.Stock == 0 ? Vector2.One * .12f : Vector2.Zero);
        var min = item.Position - new Vector3(size.X / 2, 0, size.Y / 2);
        var max = min + new Vector3(size.X, height, size.Y);
        float near = 0, far = 1000;
        for (var axis = 0; axis < 3; axis++)
        {
            if (Mathf.Abs(direction[axis]) < .00001f)
            {
                if (origin[axis] < min[axis] || origin[axis] > max[axis]) return float.PositiveInfinity;
                continue;
            }
            var a = (min[axis] - origin[axis]) / direction[axis];
            var b = (max[axis] - origin[axis]) / direction[axis];
            near = Math.Max(near, Math.Min(a, b));
            far = Math.Min(far, Math.Max(a, b));
        }
        return near <= far ? near : float.PositiveInfinity;
    }
    public async void Capture()
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var path = ProjectSettings.GlobalizePath("user://store-screenshot.png"); GetViewport().GetTexture().GetImage().SavePng(path); Notify("Screenshot saved", path);
    }
}
