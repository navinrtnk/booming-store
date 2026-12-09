// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using Godot;

namespace BoomingStore;

/// <summary>Runs visible visits and settles the same baskets reported in market sales.</summary>
internal partial class RivalShowroom : Node3D
{
    internal sealed record Display(Product Product, Vector3 Stand, Vector3 LookAt, Node3D Merchandise);
    private enum VisitStage { Inbound, Browsing, Looking, Line, Paying, Leaving }
    private sealed class Visit(PersonActor actor)
    {
        public PersonActor Actor { get; } = actor;
        public VisitStage Stage { get; set; }
        public Display? Display { get; set; }
        public float Timer { get; set; }
        public int Browsed { get; set; }
        public List<(Product Product, decimal Price)> Basket { get; } = [];
    }

    private readonly List<Visit> _visits = [];
    private readonly Queue<Visit> _line = new();
    private readonly LinkedList<PersonActor> _pool = [];
    private const int VisitorPoolLimit = 6;
    private const int Capacity = 6;
    private const float PaymentTime = 4.4f;
    private StoreGame _game = null!;
    private RivalStore _rival;
    private StoreItem _register = null!;
    private List<Display> _displays = null!;
    private List<Rect2> _obstacles = null!;
    private Label3D _sign = null!;
    private PersonActor _cashier = null!, _associate = null!;
    private readonly RandomNumberGenerator _random = new();
    private float _arriveIn, _associateIn;
    private float _chatIn;
    private int _tickets;
    private MarketProgress? _displayMarket;
    private int _displayRevision = -1;
    private bool _open, _staffVisible;
    private decimal _observedRecruitment;
    private PersonActor? _helping;
    internal IEnumerable<PersonActor> MovingArea
    {
        get
        {
            if (_staffVisible) { yield return _cashier; yield return _associate; }
            foreach (var visit in _visits) yield return visit.Actor;
        }
    }
    private static readonly Vector3 DoorIn = new(-.33f, 0, 4.37f), DoorOut = new(.34f, 0, 4.45f);
    private static readonly Vector3 BrowseEntrance = new(-.65f, 0, 3.54f);

    internal int ActiveVisitors => _visits.Count;
    internal RivalStore Store => _rival;
    internal int CompletedVisits { get; private set; }
    internal int PurchasedDepartures { get; private set; }
    internal int ReachedShopFloor { get; private set; }
    internal int ActiveStaff => _staffVisible ? 2 : 0;
    internal string RouteStatus => string.Join(", ", _visits.Select(visit =>
        $"{visit.Stage} at {visit.Actor.Position} aiming for {visit.Actor.Destination}"));

    internal bool CanStep(Vector3 from, Vector3 to) => ShopNavigation.ClearSegment(from, to, _obstacles);
    internal bool HoldsServicePosition(PersonActor actor) =>
        actor == _cashier || _line.TryPeek(out var first) && first.Actor == actor && first.Stage == VisitStage.Paying;

    internal void Build(StoreGame game, RivalStore rival, StoreItem register, List<Display> displays, Label3D sign, List<Rect2> obstacles)
    {
        _game = game;
        _rival = rival;
        _register = register;
        _displays = displays;
        _obstacles = obstacles;
        _sign = sign;
        _random.Seed = (ulong)(2441 + (int)rival * 761 + (int)(game.State.WorldHours * 27));
        _arriveIn = rival == RivalStore.Electronics ? 2 : 7;
        _associateIn = 4;
        _cashier = Person("RivalCashier", 12 + (int)rival, (int)rival * 2);
        _cashier.PlaceAt(CheckoutCoordinator.StaffSpot(register));
        _cashier.OrientToward(register.Position);
        _associate = Person("RivalSalesAssociate", 17 + (int)rival, (int)rival * 2 + 1);
        _associate.PlaceAt(new(1.28f, 0, .3f));
        _associate.OrientToward(DoorIn);
        _staffVisible = true;
        UpdateHours();
    }

    public override void _Process(double delta)
    {
        if (_game.State.Market is not { } market) return;
        UpdateListings(market);
        if (_game.Speed <= 0) return;
        var dt = Mathf.Min((float)delta, .1f) * _game.Speed;
        UpdateHours();
        if (_open)
        {
            var hour = StoreClock.Hour(_game.State);
            var traffic = hour < 12 ? .84f : hour < 17 ? 1.28f : 1.48f;
            _arriveIn -= dt * traffic;
            if (_arriveIn <= 0 && _visits.Count < Capacity && _visits.All(v => v.Stage != VisitStage.Inbound))
            {
                SpawnVisit();
                _arriveIn = Range(10, 18);
            }
        }
        var checkouts = _line.TryPeek(out var first) && first.Stage == VisitStage.Paying;
        var customer = first?.Actor.GlobalPosition + Vector3.Up * 1.44f;
        if (_staffVisible)
        {
            TradeGestures.Checkout(_cashier, _register, customer, checkouts ? 1 - first!.Timer / PaymentTime : 0, dt, GlobalPosition);
            UpdateAssociate(dt);
        }
        for (var i = _visits.Count - 1; i >= 0; i--)
        {
            var visit = _visits[i];
            visit.Timer -= dt;
            if (!AdvanceVisit(visit, dt)) continue;
            _visits.RemoveAt(i);
            if (visit.Basket.Count > 0) PurchasedDepartures++;
            Recycle(visit.Actor);
            CompletedVisits++;
        }
        _chatIn -= (float)delta;
        if (_chatIn <= 0) ExchangeSmallTalk();
    }

    internal void ResetAfterTimeSkip()
    {
        foreach (var visit in _visits) Recycle(visit.Actor);
        _visits.Clear();
        _line.Clear();
        _helping = null;
        _arriveIn = _rival == RivalStore.Electronics ? 2 : 7;
        _associateIn = 4;
        _associate.PlaceAt(new(1.28f, 0, .3f));
        _associate.OrientToward(DoorIn);
        UpdateHours();
    }
    internal RivalSave Capture() => new(_rival, _random.State, _tickets, _arriveIn, _associateIn, _chatIn,
        _cashier.CaptureActor(), _associate.CaptureActor(), _helping?.AppearanceId ?? -1,
        _visits.Select(visit => new RivalVisitSave(visit.Actor.CaptureActor(), (int)visit.Stage, visit.Display?.Product.Id,
            visit.Timer, visit.Browsed, visit.Basket.Select(line => new RivalLineSave(line.Product.Id, line.Price)).ToArray())).ToArray(),
        _line.Select(visit => visit.Actor.AppearanceId).ToArray());
    internal static bool ValidStage(int stage) => Enum.IsDefined((VisitStage)stage);
    internal static bool UsesDisplay(int stage) => (VisitStage)stage is VisitStage.Browsing or VisitStage.Looking;
    internal static bool InLine(int stage) => (VisitStage)stage is VisitStage.Line or VisitStage.Paying;
    internal void Restore(RivalSave saved)
    {
        UpdateListings(_game.State.Market!);
        _random.State = saved.RandomState; _tickets = saved.Tickets;
        _arriveIn = saved.ArriveIn; _associateIn = saved.AssociateIn; _chatIn = saved.ChatIn;
        foreach (var entry in saved.Visits)
        {
            var actor = Person("RivalCustomer", entry.Actor.Profile, entry.Actor.Appearance);
            actor.RestoreActor(entry.Actor);
            var visit = new Visit(actor)
            {
                Stage = (VisitStage)entry.Stage, Timer = entry.Timer, Browsed = entry.Browsed,
                Display = _displays.FirstOrDefault(display => display.Product.Id == entry.Display)
            };
            visit.Basket.AddRange(entry.Basket.Select(line => (Catalog.Get(line.Product), line.Price)));
            _visits.Add(visit);
        }
        var visits = _visits.ToDictionary(visit => visit.Actor.AppearanceId);
        foreach (var id in saved.Queue) _line.Enqueue(visits[id]);
        _helping = visits.GetValueOrDefault(saved.Helping)?.Actor;
        UpdateHours();
        _cashier.RestoreActor(saved.Cashier); _associate.RestoreActor(saved.Associate);
        var actors = MovingArea.ToDictionary(actor => actor.AppearanceId);
        foreach (var entry in saved.Visits) visits[entry.Actor.Appearance].Actor.RestoreYield(entry.Actor, actors);
    }

    private void Recycle(PersonActor actor)
    {
        actor.ResetPurchase();
        actor.ResetSocial();
        actor.ReleaseAppearance();
        actor.Hide();
        actor.SetProcess(false);
        _pool.AddLast(actor);
        if (_pool.Count <= VisitorPoolLimit) return;
        _pool.First!.Value.QueueFree();
        _pool.RemoveFirst();
    }

    private PersonActor? TakePooledVisitor(int appearance)
    {
        for (var node = _pool.First; node != null; node = node.Next)
        {
            if (node.Value.AppearanceId != appearance) continue;
            _pool.Remove(node);
            return node.Value;
        }
        return null;
    }

    private void UpdateHours()
    {
        _open = NeighborhoodMarket.RivalOpen(_game.State.WorldHours);
        var hoursText = _open ? "OPEN" : "CLOSED";
        if (_sign.Text != hoursText) _sign.Text = hoursText;
        var staffed = _open || _visits.Count > 0;
        if (staffed == _staffVisible) return;
        _staffVisible = staffed;
        foreach (var actor in new[] { _cashier, _associate })
        {
            actor.Visible = staffed;
            actor.SetProcess(staffed);
            if (!staffed) actor.ResetSocial();
        }
    }

    private PersonActor Person(string name, int profile, int appearance)
    {
        var actor = new PersonActor { Name = name };
        AddChild(actor);
        actor.Build(_game, profile, ambient: true, appearance: appearance);
        if (name != "RivalCustomer") actor.RoutePriority = 1;
        return actor;
    }

    private void SpawnVisit()
    {
        var ticket = _tickets++;
        var appearance = _game.Cast.ChooseVisitor();
        var actor = TakePooledVisitor(appearance) ?? Person("RivalCustomer", ticket * 3 + 24 + (int)_rival, appearance);
        actor.ClaimAppearance();
        var side = _rival == RivalStore.Electronics ? -1 : 1;
        actor.PlaceAt(new(side * 7.15f, 0, 6.10f + ticket % 3 * .24f));
        actor.OrientToward(new(side * 1.9f, 0, 6.35f));
        actor.Show(); actor.SetProcess(true);
        actor.WalkCourse(new(side * 1.8f, 0, 6.14f), new(-.40f, 0, 5.32f), DoorIn, BrowseEntrance);
        _visits.Add(new(actor));
    }

    private bool AdvanceVisit(Visit visit, float dt)
    {
        var actor = visit.Actor;
        switch (visit.Stage)
        {
            case VisitStage.Inbound when !actor.IsWalking:
                ReachedShopFloor++;
                _game.Audio.Play(ShopSound.Door, actor.GlobalPosition, distant: true);
                Browse(visit);
                break;
            case VisitStage.Browsing when !actor.IsWalking && !actor.IsYielding:
                visit.Stage = VisitStage.Looking;
                visit.Timer = Range(7, 14);
                var display = visit.Display!;
                actor.React(PersonBeat.Admire, ToGlobal(display.LookAt));
                break;
            case VisitStage.Looking:
                actor.Face(visit.Display!.LookAt, dt);
                if (visit.Timer <= 0) Decide(visit);
                break;
            case VisitStage.Line when !actor.IsWalking && !actor.IsYielding && _line.TryPeek(out var next) && next == visit:
                visit.Stage = VisitStage.Paying;
                visit.Timer = PaymentTime;
                var clerk = _cashier.GlobalPosition + Vector3.Up * 1.45f;
                actor.React(PersonBeat.Chat, clerk);
                _cashier.React(PersonBeat.Greeting, actor.GlobalPosition + Vector3.Up * 1.45f);
                break;
            case VisitStage.Paying:
                actor.Face(_register.Position, dt);
                if (visit.Timer > 0) break;
                NeighborhoodMarket.RecordRivalCheckout(_game.State, _rival, visit.Basket);
                actor.MarkPurchased();
                _game.Audio.Play(ShopSound.Checkout, actor.GlobalPosition, distant: true);
                actor.React(PersonBeat.Thanks, _cashier.GlobalPosition + Vector3.Up * 1.4f);
                _line.Dequeue();
                UpdateLine();
                Leave(visit);
                break;
            case VisitStage.Leaving:
                if (actor.Stalled) Leave(visit);
                return !actor.IsWalking;
        }
        return false;
    }

    private void Browse(Visit visit)
    {
        var available = _displays.Where(display => display.Merchandise.Visible && display != visit.Display &&
            _visits.All(other => other == visit || other.Display != display || other.Stage is not (VisitStage.Looking or VisitStage.Browsing))).ToArray();
        if (available.Length == 0) { FinishBrowsing(visit); return; }
        var target = available[_random.RandiRange(0, available.Length - 1)];
        visit.Display = target;
        visit.Stage = VisitStage.Browsing;
        WalkSalesFloor(visit.Actor, target.Stand);
    }

    private void Decide(Visit visit)
    {
        var product = visit.Display!.Product;
        if (_game.State.Market is { } market && NeighborhoodMarket.RivalPrice(market, product) is { } price)
        {
            var roll = _random.Randf();
            var chance = NeighborhoodMarket.RivalPurchaseChance(_game.State, _game.Open, product, price);
            if (roll < chance) visit.Basket.Add((product, price));
            else if (_game.Open && roll < .79 && NeighborhoodMarket.PlayerShelfPrice(_game.State, product) < price)
                NeighborhoodMarket.RecordPriceChoice(_game.State, product, wonByPlayer: true);
        }
        visit.Browsed++;
        if (visit.Browsed == 1 && _random.Randf() < (visit.Basket.Count == 0 ? .65 : .30))
            Browse(visit);
        else FinishBrowsing(visit);
    }

    private void FinishBrowsing(Visit visit)
    {
        if (visit.Basket.Count == 0) { Leave(visit); return; }
        visit.Stage = VisitStage.Line;
        _line.Enqueue(visit);
        UpdateLine();
    }

    private void UpdateLine()
    {
        var index = 0;
        foreach (var visit in _line)
        {
            var goal = CheckoutCoordinator.LineSpot(_register, index++);
            if (visit.Stage != VisitStage.Line || visit.Actor.Destination is { } existing && existing.IsEqualApprox(goal)) continue;
            WalkSalesFloor(visit.Actor, goal);
        }
    }

    private void Leave(Visit visit)
    {
        visit.Stage = VisitStage.Leaving;
        var side = _rival == RivalStore.Electronics ? -1 : 1;
        var actor = visit.Actor;
        var porch = new Vector3(.53f, 0, 5.54f);
        var promenade = new Vector3(side * 1.9f, 0, 6.85f);
        var exit = new Vector3(side * 7.25f, 0, 6.85f);
        if (actor.Position.Z >= porch.Z)
        {
            actor.WalkCourse(promenade, exit);
            return;
        }
        if (actor.Position.Z >= 4.80f)
        {
            actor.WalkCourse(porch, promenade, exit);
            return;
        }
        var aisle = FindSalesFloorRoute(actor.Position, DoorOut);
        actor.WalkCourse([.. aisle, porch, promenade, exit]);
    }

    private void WalkSalesFloor(PersonActor actor, Vector3 goal) => actor.WalkCourse(FindSalesFloorRoute(actor.Position, goal));

    private Vector3[] FindSalesFloorRoute(Vector3 from, Vector3 goal)
    {
        if (CanStep(from, goal)) return [goal];
        Vector3[] points =
        [
            from, goal, new(-1.02f, 0, -2.46f), new(1.66f, 0, -2.46f),
            new(-1.02f, 0, 3.58f), new(1.66f, 0, 3.58f), new(.33f, 0, 3.85f),
            new(-1.03f, 0, from.Z), new(1.68f, 0, from.Z),
            new(-1.03f, 0, goal.Z), new(1.68f, 0, goal.Z)
        ];
        var distances = Enumerable.Repeat(float.PositiveInfinity, points.Length).ToArray();
        var parents = Enumerable.Repeat(-1, points.Length).ToArray();
        var open = new PriorityQueue<int, float>();
        distances[0] = 0;
        open.Enqueue(0, 0);
        while (open.TryDequeue(out var current, out var distance))
        {
            if (distance > distances[current]) continue;
            if (current == 1)
            {
                var route = new List<Vector3>();
                for (var index = 1; index > 0; index = parents[index]) route.Add(points[index]);
                route.Reverse();
                return [.. route];
            }
            for (var next = 1; next < points.Length; next++)
            {
                var cost = distance + points[current].DistanceTo(points[next]);
                if (cost >= distances[next] || !CanStep(points[current], points[next])) continue;
                distances[next] = cost;
                parents[next] = current;
                open.Enqueue(next, cost);
            }
        }
        return [goal];
    }

    private void UpdateAssociate(float dt)
    {
        if (_associate.IsWalking) return;
        if (_helping is { Visible: true } customer) _associate.Face(customer.Position, dt);
        var shopper = _visits.FirstOrDefault(visit => visit.Stage == VisitStage.Looking && visit.Display != null);
        _associateIn -= dt;
        if (shopper == null || _associateIn > 0) return;
        _associateIn = Range(10, 22);
        var spot = shopper.Actor.Position;
        var goal = new Vector3(Mathf.Sign(spot.X) * 1.32f, 0, Mathf.Clamp(spot.Z - .63f, -2.45f, 3.65f));
        if (_associate.Position.DistanceTo(goal) > .62f) WalkSalesFloor(_associate, goal);
        _helping = shopper.Actor;
        _associate.React(PersonBeat.Hello, shopper.Actor.EyeFocus, VoiceLine.Greeting);
        shopper.Actor.React(PersonBeat.Listen, _associate.EyeFocus, VoiceLine.Agree, .82f);
    }

    private void ExchangeSmallTalk()
    {
        _chatIn = 1;
        var browsers = _visits.Where(visit => visit.Stage == VisitStage.Looking && !visit.Actor.HasSocialBeat).ToArray();
        for (var i = 0; i < browsers.Length; i++)
        for (var j = i + 1; j < browsers.Length; j++)
        {
            var first = browsers[i].Actor;
            var second = browsers[j].Actor;
            if (first.Position.DistanceSquaredTo(second.Position) > 3.3f) continue;
            if (second.SocialInitiative > first.SocialInitiative) (first, second) = (second, first);
            first.React(PersonBeat.Chat, second.EyeFocus, VoiceLine.Browse);
            second.React(PersonBeat.Listen, first.EyeFocus, VoiceLine.Agree, .82f);
            _chatIn = 15 / first.SocialInitiative;
            return;
        }
    }

    internal void UpdateListings(MarketProgress market)
    {
        if (market == _displayMarket && market.RivalRevision == _displayRevision) return;
        var recruitment = market.RecordedTrade.GetValueOrDefault(_rival)?.Recruitment ?? 0;
        if ((recruitment > 0) != (_observedRecruitment > 0))
        {
            _associate.ResetSocial();
            _associate.ReleaseAppearance();
            _associate.QueueFree();
            _associate = recruitment > 0 ? Person("RivalSalesSpecialist", 29 + (int)_rival, 4 + (int)_rival) :
                Person("RivalSalesAssociate", 17 + (int)_rival, (int)_rival * 2 + 1);
            _associate.PlaceAt(new(1.28f, 0, .3f));
            _associate.OrientToward(DoorIn);
            _associate.Visible = _staffVisible;
            _associate.SetProcess(_staffVisible);
            _helping = null;
        }
        _observedRecruitment = recruitment;
        _displayMarket = market;
        _displayRevision = market.RivalRevision;
        foreach (var display in _displays) display.Merchandise.Visible = NeighborhoodMarket.RivalPrice(market, display.Product) != null;
    }

    private float Range(float minimum, float maximum) => _random.RandfRange(minimum, maximum);
}
