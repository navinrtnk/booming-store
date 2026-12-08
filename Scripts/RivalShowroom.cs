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
    private readonly Stack<PersonActor> _pool = new();
    private const int Capacity = 6;
    private const float PaymentTime = 4.4f;
    private StoreGame _game = null!;
    private RivalStore _rival;
    private StoreItem _register = null!;
    private List<Display> _displays = null!;
    private Label3D _sign = null!;
    private PersonActor _cashier = null!, _associate = null!;
    private Random _random = null!;
    private float _arriveIn, _associateIn;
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
            if (_staffVisible) yield return _associate;
            foreach (var visit in _visits) yield return visit.Actor;
        }
    }
    private static readonly Vector3 DoorIn = new(-.33f, 0, 4.37f), DoorOut = new(.34f, 0, 4.45f);
    private static readonly Vector3 BrowseEntrance = new(-.65f, 0, 3.54f);

    internal int ActiveVisitors => _visits.Count;
    internal int CompletedVisits { get; private set; }
    internal int PurchasedDepartures { get; private set; }
    internal int ReachedShopFloor { get; private set; }
    internal int ActiveStaff => _staffVisible ? 2 : 0;

    internal void Build(StoreGame game, RivalStore rival, StoreItem register, List<Display> displays, Label3D sign)
    {
        _game = game;
        _rival = rival;
        _register = register;
        _displays = displays;
        _sign = sign;
        _random = new(2441 + (int)rival * 761 + (int)(game.State.WorldHours * 27));
        _arriveIn = rival == RivalStore.Electronics ? 2 : 7;
        _associateIn = 4;
        _cashier = Person("RivalCashier", 12 + (int)rival);
        _cashier.PlaceAt(CheckoutCoordinator.StaffSpot(register));
        _cashier.OrientToward(register.Position);
        _associate = Person("RivalSalesAssociate", 17 + (int)rival);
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

    private void Recycle(PersonActor actor)
    {
        actor.ResetPurchase();
        actor.Hide();
        actor.SetProcess(false);
        _pool.Push(actor);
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
        { actor.Visible = staffed; actor.SetProcess(staffed); }
    }

    private PersonActor Person(string name, int profile)
    {
        var actor = new PersonActor { Name = name };
        AddChild(actor);
        actor.Build(_game, profile, ambient: true);
        return actor;
    }

    private void SpawnVisit()
    {
        var ticket = _tickets++;
        var actor = _pool.TryPop(out var pooled) ? pooled : Person("RivalCustomer", ticket * 3 + 24 + (int)_rival);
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
            case VisitStage.Browsing when !actor.IsWalking:
                visit.Stage = VisitStage.Looking;
                visit.Timer = Range(7, 14);
                var display = visit.Display!;
                actor.React(PersonBeat.Admire, ToGlobal(display.LookAt));
                break;
            case VisitStage.Looking:
                actor.Face(visit.Display!.LookAt, dt);
                if (visit.Timer <= 0) Decide(visit);
                break;
            case VisitStage.Line when !actor.IsWalking && _line.TryPeek(out var next) && next == visit:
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
                return !actor.IsWalking;
        }
        return false;
    }

    private void Browse(Visit visit)
    {
        var available = _displays.Where(display => display.Merchandise.Visible && display != visit.Display &&
            _visits.All(other => other == visit || other.Display != display || other.Stage is not (VisitStage.Looking or VisitStage.Browsing))).ToArray();
        if (available.Length == 0) { FinishBrowsing(visit); return; }
        var target = available[_random.Next(available.Length)];
        visit.Display = target;
        visit.Stage = VisitStage.Browsing;
        visit.Actor.WalkCourse(new(-.64f, 0, visit.Actor.Position.Z), new(-.64f, 0, target.Stand.Z), target.Stand);
    }

    private void Decide(Visit visit)
    {
        var product = visit.Display!.Product;
        if (_game.State.Market is { } market && NeighborhoodMarket.RivalPrice(market, product) is { } price)
        {
            var roll = _random.NextDouble();
            var chance = NeighborhoodMarket.RivalPurchaseChance(_game.State, _game.Open, product, price);
            if (roll < chance) visit.Basket.Add((product, price));
            else if (_game.Open && roll < .79 && NeighborhoodMarket.PlayerShelfPrice(_game.State, product) < price)
                NeighborhoodMarket.RecordPriceChoice(_game.State, product, wonByPlayer: true);
        }
        visit.Browsed++;
        if (visit.Browsed == 1 && _random.NextDouble() < (visit.Basket.Count == 0 ? .65 : .30))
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
            visit.Actor.WalkCourse(new(-.64f, 0, visit.Actor.Position.Z), new(-.64f, 0, goal.Z), goal);
        }
    }

    private void Leave(Visit visit)
    {
        visit.Stage = VisitStage.Leaving;
        var side = _rival == RivalStore.Electronics ? -1 : 1;
        var actor = visit.Actor;
        actor.WalkCourse(new(1.33f, 0, actor.Position.Z), new(1.33f, 0, 3.63f), DoorOut,
            new(.53f, 0, 5.54f), new(side * 1.9f, 0, 6.85f), new(side * 7.25f, 0, 6.85f));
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
        if (_associate.Position.DistanceTo(goal) > .62f) _associate.WalkCourse(new(1.32f, 0, _associate.Position.Z), new(1.32f, 0, goal.Z), goal);
        _helping = shopper.Actor;
        _associate.React(PersonBeat.Greeting, shopper.Actor.GlobalPosition + Vector3.Up * 1.46f);
        shopper.Actor.React(PersonBeat.Chat, _associate.GlobalPosition + Vector3.Up * 1.46f);
    }

    internal void UpdateListings(MarketProgress market)
    {
        if (market == _displayMarket && market.RivalRevision == _displayRevision) return;
        var recruitment = market.RecordedTrade.GetValueOrDefault(_rival)?.Recruitment ?? 0;
        if ((recruitment > 0) != (_observedRecruitment > 0))
        {
            _associate.QueueFree();
            _associate = recruitment > 0 ? Person("RivalSalesSpecialist", 29 + (int)_rival) : Person("RivalSalesAssociate", 17 + (int)_rival);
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

    private float Range(float minimum, float maximum) => Mathf.Lerp(minimum, maximum, (float)_random.NextDouble());
}
