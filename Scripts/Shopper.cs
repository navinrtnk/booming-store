// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using Godot;

namespace BoomingStore;

public partial class Shopper : PersonActor
{
    public enum Activity { Arriving, Walking, Browsing, LookingAround, WaitingForStock, Queueing, Paying, Leaving, Exiting, Hesitating }
    public Activity State { get; private set; }
    public enum Concern { None, Price, Undecided, StockWait, CheckoutWait, CannotBrowse }
    public Concern CurrentConcern { get; private set; }
    public int AlertPriority => CurrentConcern switch
    {
        Concern.CheckoutWait or Concern.StockWait => Morale.Mood == CustomerMood.Disappointed ? 3 : 2,
        Concern.Price or Concern.Undecided => 2,
        Concern.CannotBrowse => 1,
        _ => 0
    };
    private const float ReconsiderSeconds = 16;
    private const int WaitWarningThreshold = 120;
    private float _decisionRoll;
    private bool _staffResponding;
    private Concern _lastDeclined;
    public int RegisterId { get; set; }
    internal ulong VisitId { get; private set; }
    public float BrowseDuration { get; private set; }
    public StoreItem? Choice { get; private set; }
    public CustomerMorale Morale { get; } = new();
    private FloatingLabel _moraleLabel = null!;
    private int _lastMeter = -1;
    private CustomerMood? _lastMood;
    private static readonly Color HappyColor = new("a5efb7"), NeutralColor = new("ffe394"), DisappointedColor = new("ffada2");
    private float _timer, _paymentDuration;
    public float PaymentProgress => State == Activity.Paying ? 1 - _timer / _paymentDuration : 0;
    private int _browseGoal, _basketGoal;
    private float _nextQueueRoute, _stockCheck, _conversationGrace, _viewRetry;
    private int _conversations, _pitchLevel;
    private readonly HashSet<string> _viewed = [];
    private readonly HashSet<string> _declinedModels = [];
    private string? _wantedModel, _pitchedModel, _offeredModel;
    private bool _ownerChat, _ownerOffer;
    public bool CanChatWithOwner => !_ownerChat && CanStartOwnerInteraction;
    public bool CanReceiveOffer => !_ownerOffer && CanStartOwnerInteraction &&
        (_game.CartCount(this) > 0 || Choice != null && !Choice.Used && StoreTrading.CourtesyPrice(Choice.Price, Choice.UnitCost) < Choice.Price);
    internal bool CanStartOwnerInteraction => !Finished && State is not (Activity.Paying or Activity.Leaving or Activity.Exiting or Activity.Arriving);
    private bool _inConversation;
    internal bool InOwnerConversation => _inConversation;
    internal bool ReceivingSalesHelp => _staffResponding;
    internal bool AvailableForSocial => CanStartOwnerInteraction && !_inConversation && !_staffResponding && !IsYielding;
    internal bool BrowsingWithOthers => AvailableForSocial && !IsWalking && State is Activity.Browsing or Activity.LookingAround;
    internal float SocialCooldown { get; set; }
    public bool OpenToHelp => !_inConversation && _conversations < 2 && _conversationGrace <= 0 &&
        State is Activity.Browsing or Activity.Hesitating or Activity.WaitingForStock or Activity.Queueing;
    public bool WaitingForService => State is Activity.WaitingForStock or Activity.Queueing;
    private readonly HashSet<int> _picked = [];
    private string SayText { set => Say(value); }
    private void BuildActor(StoreGame game, int profile, int? appearance)
    {
        base.Build(game, profile, appearance: appearance);
        _moraleLabel = FloatingLabel.Create(this, game.FloatingLabels, game.Camera, "Morale", "Happy", new(0, EyeFocus.Y - GlobalPosition.Y + .82f, 0), 13);
    }
    public void Build(StoreGame game, int profile)
    {
        VisitId = game.AllocateShopperId();
        BuildActor(game, profile, null);
        var basketRoll = _game.NextShoppingRoll(); _basketGoal = basketRoll < .02f ? 3 : basketRoll < .14f ? 2 : 1;
        _browseGoal = 1 + (int)(_game.NextShoppingRoll() * 3);
        State = Activity.Arriving; _timer = Between(3, 5);
        Rotation = new(0, Mathf.Atan2(game.Navigation.EntranceDirection.X, game.Navigation.EntranceDirection.Z), 0);
        PlaceAt(game.Navigation.Entrance - game.Navigation.EntranceDirection * 1.15f);
        WalkCourse(game.Navigation.Entrance, game.Navigation.ArrivalSpot);
    }
    internal ShopperSave Capture(CartSave cart) => new(VisitId, CaptureActor(), State, CurrentConcern, _lastDeclined, RegisterId,
        Choice?.Id ?? 0, Morale.WaitSeconds, _timer, _paymentDuration, BrowseDuration, _decisionRoll, _browseGoal, _basketGoal,
        _nextQueueRoute, _stockCheck, _conversationGrace, _viewRetry, _conversations, _pitchLevel, [.. _viewed], [.. _declinedModels],
        _wantedModel, _pitchedModel, _offeredModel, _ownerChat, _ownerOffer, _inConversation, _staffResponding, SocialCooldown, [.. _picked], cart, Finished);

    internal void Restore(StoreGame game, ShopperSave saved, IReadOnlyDictionary<int, StoreItem> items)
    {
        VisitId = saved.Id;
        BuildActor(game, saved.Actor.Profile, saved.Actor.Appearance);
        State = saved.Activity; CurrentConcern = saved.Concern; _lastDeclined = saved.LastDeclined; RegisterId = saved.Register;
        Choice = items.GetValueOrDefault(saved.Choice); Morale.Restore(saved.Wait);
        _timer = saved.Timer; _paymentDuration = saved.PaymentDuration; BrowseDuration = saved.BrowseDuration;
        _decisionRoll = saved.DecisionRoll; _browseGoal = saved.BrowseGoal; _basketGoal = saved.BasketGoal;
        _nextQueueRoute = saved.QueueRoute; _stockCheck = saved.StockCheck; _conversationGrace = saved.ConversationGrace; _viewRetry = saved.ViewRetry;
        _conversations = saved.Conversations; _pitchLevel = saved.PitchLevel;
        _viewed.UnionWith(saved.Viewed); _declinedModels.UnionWith(saved.Declined); _picked.UnionWith(saved.Picked);
        _wantedModel = saved.Wanted; _pitchedModel = saved.Pitched; _offeredModel = saved.Offered;
        _ownerChat = saved.OwnerChat; _ownerOffer = saved.OwnerOffer; _inConversation = saved.InConversation; _staffResponding = saved.StaffResponding;
        SocialCooldown = saved.SocialCooldown; HasBasket = saved.Cart.Lines.Length > 0; Finished = saved.Finished;
        RestoreActor(saved.Actor);
        if (CurrentConcern != Concern.None) SetThoughtColor(new("ffe394"));
        UpdateMoraleLabel(Morale.Mood);
    }
    public override void _Process(double delta)
    {
        var dt = Mathf.Min((float)delta, .1f) * _game.Speed;
        if (Finished || dt == 0) return;
        SocialCooldown = Math.Max(0, SocialCooldown - (float)delta);
        var waiting = WaitingForService;
        var calmTime = Math.Min(delta, Math.Max(0, _conversationGrace));
        _conversationGrace = Math.Max(0, _conversationGrace - (float)calmTime);
        Morale.Advance(delta - calmTime, waiting, State == Activity.WaitingForStock);
        var mood = Morale.Mood;
        UpdateMoraleLabel(mood);
        if (waiting)
        {
            if (Morale.WaitSeconds >= WaitWarningThreshold)
                SetConcern(State == Activity.WaitingForStock ? Concern.StockWait : Concern.CheckoutWait);
            else if (CurrentConcern is Concern.StockWait or Concern.CheckoutWait) ClearConcern();
        }
        if (waiting && Morale.ReadyToLeave)
        {
            var reason = State == Activity.WaitingForStock ? "Left · waited too long for stock" : "Left · checkout wait";
            if (_game.CartCount(this) > 0) _game.Abandon(this);
            Leave(reason);
        }
        if (!_inConversation && !(State == Activity.Hesitating && _staffResponding))
            _timer -= State == Activity.Hesitating ? Mathf.Min((float)delta, .1f) : dt;
        _nextQueueRoute -= dt; _stockCheck -= dt;
        var walkTime = ShopperMotion.WalkingTime(Mathf.Min((float)delta, .1f), _game.Speed);
        var motion = StepPerson(walkTime);
        if (ConsumeRouteFailure())
        {
            if (State == Activity.Walking || State == Activity.WaitingForStock) RetryViewing();
            else if (State == Activity.Queueing) LookForLine();
            else if (State == Activity.Leaving) ExitStore();
        }
        if (State == Activity.WaitingForStock && !_game.Open)
        {
            if (_game.CartCount(this) > 0) QueueCart(); else Leave();
        }
        if (!_inConversation && _stockCheck <= 0 && (State == Activity.WaitingForStock ||
            (State is Activity.Walking or Activity.Browsing or Activity.Hesitating && Choice?.Stock == 0)))
            SeekWantedModel();
        if (!IsWalking && !IsYielding && !_inConversation)
            switch (State)
            {
                case Activity.Arriving: if (_timer <= 0) BrowseNext(); break;
                case Activity.Walking:
                    if (Choice is not { Stock: > 0 }) { SeekWantedModel(); break; }
                    State = Activity.Browsing; _timer = BrowseDuration = Between(8, 14); SayText = "A closer look…";
                    _viewed.Add(Choice.Kind);
                    React(PersonBeat.Admire, ProductFocus(Choice), VoiceLine.Browse); break;
                case Activity.Browsing:
                    if (Choice != null) Face(Choice.Position, dt);
                    if (_timer <= 0) Decide(); break;
                case Activity.Hesitating:
                    if (Choice is { } pending)
                    {
                        Face(pending.Position, dt);
                        if (WantsToBuy(pending)) { Buy(pending); break; }
                    }
                    if (_timer <= 0) FinishHesitation();
                    break;
                case Activity.LookingAround:
                    if (_timer <= 0)
                    {
                        if (CurrentConcern == Concern.CannotBrowse && _wantedModel == null) Leave("Left · couldn't reach a display");
                        else BrowseNext();
                    }
                    break;
                case Activity.WaitingForStock:
                    if (Choice != null) Face(Choice.Position, dt);
                    break;
                case Activity.Queueing:
                    var index = _game.Registers.IndexOf(this);
                    var spot = _game.QueueSpot(this);
                    if (Position.DistanceTo(spot) > .2f) { if (_nextQueueRoute <= 0) LookForLine(spot); }
                    else if (index == 0 && _game.CanServe(this))
                    { ClearConcern(); State = Activity.Paying; _timer = _paymentDuration = Between(3.5f, 5.5f); SayText = "Checking out"; _game.BeginPayment(this); }
                    else if (index == 0 && CurrentConcern == Concern.None) SayText = "Waiting for you";
                    break;
                case Activity.Paying:
                    if (!_game.CanServe(this)) { State = Activity.Queueing; _game.Registers.Assign(this); LookForLine(); SayText = "Waiting for a cashier"; break; }
                    Face(_game.RegisterFor(this)!.Position, dt);
                    if (_timer <= 0)
                    {
                        _bought = _game.CompleteSale(this);
                        SayText = _bought ? "Lovely. Thank you!" : "Maybe next time";
                        _game.LeaveQueue(this); Leave();
                    }
                    break;
                case Activity.Leaving: ExitStore(); break;
                case Activity.Exiting: Finished = true; _game.LeaveQueue(this); break;
            }
        if (!_inConversation)
            AttentionTarget = State is Activity.Browsing or Activity.Hesitating or Activity.WaitingForStock && Choice != null ? ProductFocus(Choice) : null;
        GestureAmount = State == Activity.Browsing && _timer < 3 && _timer > .7f ? Mathf.Sin((_timer - .7f) / 2.3f * Mathf.Pi) * .55f : 0;
        Animate(walkTime, motion, Mathf.Min((float)delta, .1f));
    }
    private void UpdateMoraleLabel(CustomerMood mood)
    {
        const int segments = 5;
        var meter = (int)Math.Ceiling(Morale.Value * segments);
        if (_lastMeter == meter && _lastMood == mood) return;
        _moraleLabel.Text = $"{mood} {new string('▰', meter)}{new string('▱', segments - meter)}";
        if (_lastMood != mood)
            _moraleLabel.SetTextColor(mood switch
            {
                CustomerMood.Happy => HappyColor,
                CustomerMood.Neutral => NeutralColor,
                _ => DisappointedColor
            });
        _lastMeter = meter;
        _lastMood = mood;
    }
    private float Between(float minimum, float maximum) => Mathf.Lerp(minimum, maximum, _game.NextShoppingRoll());
    private static Vector3 ProductFocus(StoreItem item) =>
        item.Position + Vector3.Up * (item.Product.Electronics ? item.Product.Height * .61f : item.Kind is "sofa" or "loveseat" ? .58f : .22f);
    private IEnumerable<StoreItem> Products => _game.State.Items.Where(i => i.ForSale && !_picked.Contains(i.Id));

    private bool ClearViewingSpace(Vector3 point) => _game.People.All(other => other == this || other.Finished ||
        other is Shopper { State: Activity.Exiting or Activity.Leaving } ||
        other.Position.DistanceTo(point) >= .62f && (!other.IsWalking || other.Destination is not { } goal || goal.DistanceTo(point) >= .62f));

    private void BrowseNext()
    {
        if (_wantedModel != null) { SeekWantedModel(); return; }
        var models = Products.Where(item => !_viewed.Contains(item.Kind) && !_declinedModels.Contains(item.Kind))
            .GroupBy(item => item.Kind)
            .OrderBy(group => group.Any(item => item.Stock > 0) ? _game.NextShoppingRoll() : .32f + _game.NextShoppingRoll())
            .Select(group => group.Key).ToArray();
        foreach (var model in models)
        {
            _wantedModel = model; _viewRetry = 0;
            if (SeekWantedModel(allowSkip: true)) return;
        }
        _wantedModel = null;
        if (_game.CartCount(this) > 0) QueueCart();
        else if (_game.Open && (_lastDeclined == Concern.CannotBrowse || models.Length > 0))
        {
            SetConcern(Concern.CannotBrowse);
            State = Activity.LookingAround;
            _timer = 7;
        }
        else Leave(DepartureReason);
    }

    private bool SeekWantedModel(bool allowSkip = false)
    {
        _stockCheck = 1;
        var variants = Products.Where(item => item.Kind == _wantedModel).ToArray();
        var accessibleStock = false;
        foreach (var item in variants.Where(item => item.Stock > 0).OrderBy(item => item.Price)
                     .ThenBy(item => _game.Shoppers.Count(other => other != this && other.Choice == item && other.State is Activity.Walking or Activity.Browsing))
                     .ThenBy(item => item.Position.DistanceSquaredTo(Position)))
        {
            var point = _game.Navigation.ViewProduct(_game.State, item, Position, ClearViewingSpace);
            if (point is { } view && WalkTo(view))
            {
                ClearConcern();
                Choice = item;
                State = Activity.Walking; SayText = "Browsing";
                return true;
            }
            accessibleStock |= _game.Navigation.ViewProduct(_game.State, item, Position) != null;
        }
        if (accessibleStock)
        {
            if (State == Activity.WaitingForStock) return true;
            if (_viewRetry < 24) { RetryViewing(); return true; }
        }
        if (_game.Open)
        {
            foreach (var empty in variants.Where(item => item.Stock == 0).OrderBy(item => item.Position.DistanceSquaredTo(Position)))
            {
                if (State == Activity.WaitingForStock && Choice == empty &&
                    (IsWalking || _game.Navigation.ViewProduct(_game.State, empty, Position, waiting: true) != null)) return true;
                var stand = _game.Navigation.ViewProduct(_game.State, empty, Position, ClearViewingSpace, waiting: true);
                if (stand is not { } point || !WalkTo(point)) continue;
                ClearConcern();
                Choice = empty;
                State = Activity.WaitingForStock; SayText = "Waiting for stock";
                return true;
            }
        }
        if (allowSkip) return false;
        if (_game.Open && variants.Any(item => item.Stock == 0) && _viewRetry < 14) { RetryViewing(); return true; }
        if (_wantedModel != null)
        {
            _viewed.Add(_wantedModel);
            _lastDeclined = Concern.CannotBrowse;
        }
        _wantedModel = null;
        LookAround();
        return false;
    }

    private void RetryViewing()
    {
        _viewRetry += 1.6f;
        Stop();
        State = Activity.LookingAround; _timer = 1.6f; SayText = "Waiting to look";
    }

    internal void SetSalesResponse(bool assigned) => _staffResponding = assigned;

    public bool ReceiveHelp(Vector3 employee, int level)
    {
        if (!OpenToHelp) return false;
        _conversations++;
        _conversationGrace = 6;
        if (State == Activity.Hesitating) _timer = Math.Max(_timer, 5);
        Morale.Reassure();
        if (State != Activity.Queueing && _wantedModel != null)
        {
            if (_pitchedModel != _wantedModel) _pitchLevel = 0;
            _pitchedModel = _wantedModel;
            _pitchLevel = Math.Max(_pitchLevel, level);
        }
        if (CurrentConcern is Concern.StockWait or Concern.CheckoutWait && Morale.WaitSeconds < WaitWarningThreshold) ClearConcern();
        React(PersonBeat.Chat, employee + Vector3.Up * 1.4f, VoiceLine.Agree);
        return true;
    }

    internal bool BeginOwnerConversation(Vector3 owner, bool discount)
    {
        if (!CanStartOwnerInteraction || IsWalking || (discount ? !CanReceiveOffer : !CanChatWithOwner)) return false;
        if (discount)
        {
            if (!_game.TryDiscountCart(this))
            {
                if (Choice is not { Used: false } offered || StoreTrading.CourtesyPrice(offered.Price, offered.UnitCost) >= offered.Price) return false;
                _offeredModel = offered.Kind;
            }
            _ownerOffer = true;
            SayText = "5% off · thank you";
        }
        else { _ownerChat = true; SayText = "Chatting with the owner"; }
        _inConversation = true;
        _conversationGrace = Math.Max(_conversationGrace, discount ? 12 : 8);
        Morale.Reassure(discount ? 36 : 28);
        if (CurrentConcern is Concern.StockWait or Concern.CheckoutWait && Morale.WaitSeconds < WaitWarningThreshold) ClearConcern();
        React(PersonBeat.Chat, owner + Vector3.Up * 1.4f, VoiceLine.Agree);
        return true;
    }

    internal void FinishOwnerConversation()
    {
        if (!_inConversation) return;
        _inConversation = false;
        SayText = CurrentConcern != Concern.None ? ConcernLabel : State switch
        {
            Activity.WaitingForStock => "Waiting for stock", Activity.Queueing => "Ready to pay",
            Activity.Browsing => "A closer look…", _ => "Looking around"
        };
    }

    internal decimal PriceFor(StoreItem item) => !_ownerOffer || _offeredModel != item.Kind || item.Used ? item.Price :
        StoreTrading.CourtesyPrice(item.Price, item.UnitCost);

    internal void AcceptedOffer(StoreItem item)
    {
        if (_offeredModel == item.Kind) _offeredModel = null;
    }

    private void LookAround()
    { State = Activity.LookingAround; _timer = Between(1.5f, 3.5f); SayText = "Looking around"; }

    private void Decide()
    {
        if (Choice is not { Stock: > 0 } item) { SeekWantedModel(); return; }
        if (_viewed.Count < _browseGoal && _game.CartCount(this) == 0 && Products.Any(other => other.Stock > 0 && !_viewed.Contains(other.Kind) && !_declinedModels.Contains(other.Kind)))
        {
            _wantedModel = null;
            LookAround();
            return;
        }
        _decisionRoll = _game.NextShoppingRoll();
        if (WantsToBuy(item)) { Buy(item); return; }
        var comparedPrice = ComparisonPrice(item) ?? item.Product.Price;
        SetConcern(PriceFor(item) > comparedPrice ? Concern.Price : Concern.Undecided);
        State = Activity.Hesitating;
        _timer = ReconsiderSeconds;
    }

    internal decimal? ComparisonPrice(StoreItem item) => NeighborhoodMarket.RivalPrice(_game.State, item.Product);

    private bool WantsToBuy(StoreItem item) => _decisionRoll < PurchaseChance(item);

    private double PurchaseChance(StoreItem item)
    {
        if (item.Stock <= 0 || Morale.Mood == CustomerMood.Disappointed) return 0;
        var price = PriceFor(item);
        var ratio = (float)(price / item.Product.Price);
        var ordinary = Mathf.Clamp(.94f - Math.Max(0, ratio - .8f) * .7f, .04f, .98f);
        var nearby = ComparisonPrice(item);
        var chance = NeighborhoodMarket.PurchaseChance(price, nearby, ordinary);
        if (price < item.Price && (nearby == null || price <= nearby * 1.08m))
            chance += (1 - chance) * .12 * Morale.Value;
        var pitch = _pitchedModel == item.Kind ? _pitchLevel : 0;
        chance = SalesTraining.AssistedChance(chance, price, nearby, pitch, Morale.Value, Morale.Mood);
        if ((_ownerChat || pitch > 0) && price <= (nearby ?? item.Product.Price) * 1.08m)
            chance += (1 - chance) * .035 * Morale.Value;
        return chance;
    }

    private void Buy(StoreItem item)
    {
        ClearConcern();
        if (!_game.TakeItem(this, item)) { SeekWantedModel(); return; }
        _picked.Add(item.Id);
        _wantedModel = null;
        _lastDeclined = Concern.None;
        if (_game.CartCount(this) < _basketGoal) LookAround();
        else QueueCart();
    }

    private void FinishHesitation()
    {
        if (Choice is { } item)
        {
            _declinedModels.Add(item.Kind);
            if (CurrentConcern == Concern.Price && !item.Used && ComparisonPrice(item) is { } rival && PriceFor(item) > rival && _decisionRoll < .78f)
                NeighborhoodMarket.RecordPriceChoice(_game.State, item.Product, wonByPlayer: false);
        }
        _wantedModel = null;
        _lastDeclined = CurrentConcern;
        ClearConcern();
        if (_viewed.Count < 4) LookAround();
        else if (_game.CartCount(this) > 0) QueueCart();
        else Leave(DepartureReason);
    }

    private string DepartureReason => _lastDeclined switch
    {
        Concern.Price => "Left · price too high",
        Concern.Undecided => "Left · couldn't decide",
        Concern.CannotBrowse => "Left · couldn't reach a display",
        _ => "Left · nothing suitable"
    };

    public string ConcernLabel => CurrentConcern switch
    {
        Concern.Price => "Price concern",
        Concern.Undecided => "On the fence",
        Concern.StockWait => "Leaving soon · waiting for stock",
        Concern.CheckoutWait => "Leaving soon · checkout wait",
        Concern.CannotBrowse => "Can't reach a display",
        _ => ""
    };

    public string ConcernDetail => CurrentConcern switch
    {
        Concern.Price when Choice is { } item && ComparisonPrice(item) is { } rival && PriceFor(item) > rival =>
            $"{item.Product.Name} is ${PriceFor(item) - rival:N2} cheaper next door. Offer a discount or send a salesperson.",
        Concern.Price => "They're unsure about the price. Try a personal discount.",
        Concern.Undecided => "They haven't decided on this item. Chat about the product or offer a discount.",
        Concern.StockWait => "Restock a matching display. Chat with the shopper to give them more time.",
        Concern.CheckoutWait => "Serve the line or chat with the shopper to give them more time.",
        Concern.CannotBrowse => "Check that the front of the display has a clear aisle.",
        _ => ""
    };

    private void SetConcern(Concern concern)
    {
        if (CurrentConcern == concern) return;
        CurrentConcern = concern;
        if (concern is Concern.Price or Concern.StockWait or Concern.CheckoutWait)
            React(PersonBeat.Concern, Choice == null ? null : ProductFocus(Choice));
        SayText = ConcernLabel;
        SetThoughtColor(new Color("ffe394"));
    }

    private void ClearConcern()
    {
        if (CurrentConcern == Concern.None) return;
        CurrentConcern = Concern.None;
        SetThoughtColor(new Color("fff8ed"));
        if (State == Activity.WaitingForStock) SayText = "Waiting for stock";
        if (State == Activity.Queueing) SayText = "Ready to pay";
    }

    public void RedirectQueue() { if (State == Activity.Queueing && !_inConversation && !IsYielding) LookForLine(); }
    private void LookForLine() => LookForLine(_game.QueueSpot(this));
    private void LookForLine(Vector3 spot)
    {
        _nextQueueRoute = .65f;
        if (Position.DistanceTo(spot) <= .20f || WalkTo(spot)) return;
        if (Position.DistanceTo(_game.Navigation.ArrivalSpot) > .20f) WalkTo(_game.Navigation.ArrivalSpot);
        ConsumeRouteFailure();
    }
    internal void QueueCart()
    {
        if (!_game.JoinQueue(this)) { Leave(); return; }
        ClearConcern();
        State = Activity.Queueing; SayText = $"{_game.CartCount(this)} item(s) · ready to pay";
        React(PersonBeat.Chat, _game.Keeper.Actor.Position, VoiceLine.Agree);
        LookForLine();
    }
    private void Leave(string? reason = null)
    {
        ClearConcern();
        if (reason != null) SayText = reason;
        _inConversation = false;
        _staffResponding = false;
        State = Activity.Leaving;
        _timer = 0;
        if (!WalkTo(_game.Navigation.Entrance)) ExitStore();
    }
    private void ExitStore()
    {
        if (Position.DistanceTo(_game.Navigation.Entrance) > .25f)
        {
            // A temporarily blocked doorway can clear when a person or a return moves.
            State = Activity.Leaving;
            if (_timer > 0) return;
            _timer = 1;
            if (!WalkTo(_game.Navigation.Entrance)) ConsumeRouteFailure();
            return;
        }
        State = Activity.Exiting;
        WalkCourse(_game.Navigation.Entrance - _game.Navigation.EntranceDirection * 1.45f);
    }
}
