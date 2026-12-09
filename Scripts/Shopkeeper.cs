// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using Godot;

namespace BoomingStore;

/// <summary>One playable owner: movement, complete physical deliveries and one customer at a time.</summary>
public partial class Shopkeeper : Node
{
    private enum Work { Idle, Fetching, Collecting, Carrying, Placing, ToRegister, Serving, ToCustomer, Chatting }
    public PersonActor Actor { get; private set; } = null!;
    public int OperatingRegisterId => _checkoutRequested ? _game.State.KeeperRegisterId : 0;
    private StoreItem? Register => _game.Registers.Find(_game.State.KeeperRegisterId) ?? _game.Checkout;
    public bool Busy => _orders.Busy;
    internal bool UsingSupply => _work is Work.Fetching or Work.Collecting;
    public bool IsAtRegister => _game.CashierSpot is { } spot && !Actor.IsWalking && Actor.Position.DistanceTo(spot) < .18f;
    public string Status => _status + (Next is { } command ? " · next: " + command.Description : "");
    public KeeperCommand? Next => _game.State.NextKeeperCommand;
    private StoreGame _game = null!;
    private RestockOrders _orders = null!;
    private Work _work;
    private Shopper? _customer;
    private bool _offerDiscount;
    private float _conversationWait;
    private float _timer, _keyRepeat, _retryCheckout;
    private bool _manualWalk, _checkoutRequested;
    private string _status = "Ready · click floor to walk";
    private bool ActivePayment => _work == Work.Serving && IsAtRegister && _game.Registers.Head(OperatingRegisterId)?.State == Shopper.Activity.Paying;
    private bool ActiveTask => _work == Work.Chatting || ActivePayment || _orders.Carrying || _orders.Busy && _work != Work.Idle;
    internal bool HoldsServicePosition => _work is Work.Chatting or Work.Serving or Work.Collecting or Work.Placing;
    public bool CanServe(Shopper shopper) => _work == Work.Serving && !_orders.Busy && !_manualWalk && IsAtRegister &&
        _game.Registers.Head(OperatingRegisterId) == shopper && shopper.RegisterId == OperatingRegisterId && Register != null && (Register.CheckoutOpen || shopper.State == Shopper.Activity.Paying) && (Next == null || shopper.State == Shopper.Activity.Paying);

    public void Build(StoreGame game)
    {
        _game = game; Actor = new PersonActor { Name = "Shopkeeper" }; AddChild(Actor); Actor.Build(game, 1, shopkeeper: true);
        Actor.RoutePriority = 2;
        Actor.Say("YOU"); BindState();
    }
    public void BindState()
    {
        EndConversation();
        _orders = new(_game.State); _work = Work.Idle; _manualWalk = false; _checkoutRequested = _game.State.OwnerWorkingCheckout; if (_checkoutRequested) _work = Work.ToRegister;
        var position = new Vector3(_game.State.KeeperX, 0, _game.State.KeeperZ);
        if (!_game.Navigation.CanStand(position))
            position = Enumerable.Range(0, ShopNavigation.Width * ShopNavigation.Depth)
                .Select(i => ShopNavigation.Point(new(i % ShopNavigation.Width, i / ShopNavigation.Width)))
                .Where(p => _game.Navigation.CanReach(_game.Navigation.Entrance, p)).OrderBy(p => p.DistanceSquaredTo(position)).FirstOrDefault(_game.Navigation.Entrance);
        Actor.PlaceAt(position);
        if (_game.CashierSpot is { } counterSpot && position.DistanceTo(counterSpot) < .2f && _game.Checkout != null)
            Actor.Rotation = new(0, Mathf.DegToRad(_game.Checkout.Rotation), 0);
        Actor.SetCargo(_orders.Carrying ? _orders.Target?.Product.Name : null);
        if (_checkoutRequested && _game.CashierSpot is { } resumeSpot)
        {
            if (Actor.Position.DistanceTo(resumeSpot) < .18f) _work = Work.Serving;
            else Actor.WalkTo(resumeSpot);
        }
        ResetGesture(); _status = _orders.Busy ? "Resuming restock" : "Ready · click floor to walk";
        SyncPosition(); _game.Hud?.RefreshInspector();
    }
    public void SyncPosition() { _game.State.KeeperX = Actor.Position.X; _game.State.KeeperZ = Actor.Position.Z; }
    internal OwnerSave Capture() => new(Actor.CaptureActor(), (int)_work, _timer, _keyRepeat, _retryCheckout,
        _manualWalk, _checkoutRequested, _customer is { } customer && GodotObject.IsInstanceValid(customer) && !customer.Finished ?
            customer.VisitId : 0, _offerDiscount, _conversationWait, _status);
    internal static bool ValidStage(int stage) => Enum.IsDefined((Work)stage);
    internal void Restore(OwnerSave saved, IReadOnlyDictionary<ulong, Shopper> shoppers)
    {
        _work = (Work)saved.Stage; _timer = saved.Timer; _keyRepeat = saved.KeyRepeat; _retryCheckout = saved.RetryCheckout;
        _manualWalk = saved.ManualWalk; _checkoutRequested = saved.CheckoutRequested;
        _customer = shoppers.GetValueOrDefault(saved.Customer); _offerDiscount = saved.OfferDiscount;
        _conversationWait = saved.ConversationWait; _status = saved.Status;
        Actor.SetCargo(_orders.Carrying ? _orders.Target?.Product.Name : null);
        Actor.RestoreActor(saved.Actor);
    }
    public void Welcome(Shopper shopper)
    {
        shopper.React(PersonBeat.Greeting, Actor.Position + Vector3.Up * 1.4f, VoiceLine.Greeting);
        if (Actor.Position.DistanceTo(shopper.Position) < 10)
            Actor.React(PersonBeat.Greeting, shopper.Position + Vector3.Up * 1.4f, VoiceLine.Greeting, .65f);
    }
    public void BeginCheckout(Shopper shopper)
    {
        Actor.React(PersonBeat.Chat, shopper.Position + Vector3.Up * 1.4f, VoiceLine.Agree);
        shopper.React(PersonBeat.Chat, Actor.Position + Vector3.Up * 1.4f, VoiceLine.Agree, .65f);
    }
    public void ThankCustomer(Shopper shopper)
    {
        Actor.React(PersonBeat.Thanks, shopper.Position + Vector3.Up * 1.4f, VoiceLine.Thanks, .45f);
        shopper.React(PersonBeat.Thanks, Actor.Position + Vector3.Up * 1.4f, VoiceLine.Thanks);
    }
    public bool Request(StoreItem item)
    {
        if (!_game.State.Items.Contains(item) || item.Stock != 0 || !item.ForSale)
        { _game.Notify("That display is already stocked."); return false; }
        if (_orders.Target == item && ActiveTask)
        { _game.State.NextKeeperCommand = null; _game.Notify("She is already restocking this display."); return true; }
        return Submit(new(KeeperCommandKind.Restock, ItemId: item.Id));
    }
    public bool MoveTo(Vector3 position)
    {
        if (!_game.Navigation.CanReach(Actor.Position, position)) { _game.Notify("She can't reach that spot."); return false; }
        return Submit(new(KeeperCommandKind.Walk, position.X, position.Z));
    }
    public bool ServeCheckout(StoreItem? requested = null)
    {
        var register = _game.Registers.Available(Actor, requested?.Id ?? _game.State.KeeperRegisterId);
        if (register == null || requested != null && requested.Id != register.Id) { _game.Notify("No available register", "The other cashier already has that register, or its route is blocked."); return false; }
        return Submit(new(KeeperCommandKind.Checkout, ItemId: register.Id));
    }
    public bool ApproachCustomer(Shopper shopper, bool discount)
    {
        if (!_game.Shoppers.Contains(shopper) || (discount ? !shopper.CanReceiveOffer : !shopper.CanChatWithOwner)) return false;
        return Submit(new(discount ? KeeperCommandKind.OfferDiscount : KeeperCommandKind.Chat, ShopperId: shopper.VisitId));
    }
    public void Cancel() => Submit(new(KeeperCommandKind.Stop));
    private bool Submit(KeeperCommand command)
    {
        _game.ClearEditHistory();
        if (ActiveTask)
        {
            _game.State.NextKeeperCommand = command;
            _game.Notify("Next: " + command.Description, "She will finish this customer or delivery, then follow your newest command.");
            return true;
        }
        _game.State.NextKeeperCommand = null;
        return StartCommand(command);
    }
    private bool StartCommand(KeeperCommand command)
    {
        if (_checkoutRequested && (command.Kind != KeeperCommandKind.Checkout || command.ItemId != OperatingRegisterId) && Register is { } oldRegister) _game.Registers.SetOpen(oldRegister, false);
        EndConversation(); CloseCabinet(); _orders.Cancel(); _work = Work.Idle; _manualWalk = false; _checkoutRequested = false;
        if (command.Kind != KeeperCommandKind.Walk) Actor.Stop(); Actor.SetCargo(null); ResetGesture();
        switch (command.Kind)
        {
            case KeeperCommandKind.Walk:
                _manualWalk = Actor.WalkTo(command.Position); _status = _manualWalk ? "Walking" : "No clear route";
                return _manualWalk;
            case KeeperCommandKind.Restock:
                var item = _game.State.Items.FirstOrDefault(i => i.Id == command.ItemId);
                if (item == null || !_orders.Enqueue(item)) { _game.Notify("That display is no longer empty."); return false; }
                _status = "Fetching a replacement"; _game.Hud?.RefreshInspector();
                _game.Notify("Restocking requested", "She will collect and carry back one replacement."); return true;
            case KeeperCommandKind.Checkout:
                var assigned = _game.Registers.Available(Actor, command.ItemId);
                if (assigned == null) { _status = "No available register"; return false; }
                _game.State.KeeperRegisterId = assigned.Id;
                if (_game.CashierSpot is not { } spot || !Actor.WalkTo(spot)) { _status = "Checkout route blocked"; return false; }
                _checkoutRequested = true; _work = Work.ToRegister; _status = "Returning to checkout"; return true;
            case KeeperCommandKind.Chat:
            case KeeperCommandKind.OfferDiscount:
                _customer = _game.Shoppers.FirstOrDefault(shopper => shopper.VisitId == command.ShopperId);
                _offerDiscount = command.Kind == KeeperCommandKind.OfferDiscount;
                _conversationWait = 14;
                _timer = 0;
                _work = Work.ToCustomer;
                _status = "Approaching the customer";
                return true;
            default:
                _status = "Stopped · choose your next task"; _game.Hud?.RefreshInspector(); return true;
        }
    }
    private bool StartNextCommand()
    {
        if (Next is not { } command) return false;
        _game.State.NextKeeperCommand = null; StartCommand(command); return true;
    }
    public override void _Process(double delta)
    {
        var realDelta = Mathf.Min((float)delta, .1f); var dt = realDelta * _game.Speed;
        HandleMovementKeys(realDelta); SyncPosition();
        if (dt <= 0) return;
        if (!ActiveTask && Next != null) StartNextCommand();
        if (_work is Work.ToCustomer or Work.Chatting) { TalkToCustomer(dt); return; }
        var item = _orders.Target;
        if (_orders.Busy && item == null) { Fail("That restocking display is no longer available."); return; }
        if (item == null)
        {
            if (_manualWalk)
            {
                if (Actor.IsWalking) return;
                _manualWalk = false;
                if (Actor.ConsumeRouteFailure()) _game.Notify("Her route is blocked. Choose another floor spot.");
            }
            ServeQueue(dt); return;
        }
        if (Actor.RouteFailed) { Fail("The restocking route is blocked."); return; }
        var source = _game.State.SupplyPoint;
        switch (_work)
        {
            case Work.Idle:
                if (_orders.Carrying) { _timer -= dt; if (_timer <= 0) CarryTo(item); break; }
                if (source == null) { Fail("Place a supply cabinet to collect replacements."); break; }
                if (_game.Staff.UsingSupply) { _status = "Waiting for the supply point"; break; }
                var point = TradeGestures.SupplyApproach(_game.Navigation, source, Actor.Position);
                if (point is { } approach && !_game.HasPersonalSpace(Actor, approach, .78f)) break;
                if (point == null || !Actor.WalkTo(point.Value)) { Fail("She can't reach the supply cabinet."); break; }
                _work = Work.Fetching; _status = "Fetching a replacement"; break;
            case Work.Fetching:
                if (Actor.IsWalking) break;
                _work = Work.Collecting; _timer = TradeGestures.PickupTime;
                if (source != null) _game.Audio.Play(ShopSound.Pickup, source.Position);
                Actor.React(PersonBeat.Work, source?.Position + Vector3.Up, VoiceLine.Work); break;
            case Work.Collecting:
                _timer -= dt;
                if (source == null) { Fail("The supply point is unavailable."); break; }
                _game.UseCabinet(source, TradeGestures.Pickup(Actor, source, TradeGestures.PickupTime - _timer, dt));
                if (_timer > 0) break;
                if (!_orders.Collect()) { Fail("Not enough cash to buy this replacement."); break; }
                CloseCabinet(); Actor.SetCargo(item.Product.Name); ResetGesture(); CarryTo(item); break;
            case Work.Carrying:
                if (Actor.IsWalking) break;
                if (!_game.HasPersonalSpace(Actor, Actor.Position, .70f, includeDestinations: false)) { CarryTo(item); break; }
                _work = Work.Placing; _timer = TradeGestures.PlacementTime; _status = "Placing one item"; break;
            case Work.Placing:
                if (!_game.HasPersonalSpace(Actor, Actor.Position, .66f, includeDestinations: false)) { CarryTo(item); break; }
                _timer -= dt;
                TradeGestures.Placement(Actor, item, TradeGestures.PlacementTime - _timer, dt);
                if (_timer > 0) break;
                if (!ShopNavigation.HasRoomFor(_game.State, item, _game.People))
                { _timer = .2f; _status = "Waiting for the aisle to clear"; break; }
                var delivered = _orders.Deliver();
                if (delivered == null) { Fail("This display spot is no longer available."); break; }
                Actor.SetCargo(null); ResetGesture(); _work = Work.Idle; _status = "Ready · click floor to walk";
                _game.Audio.Play(ShopSound.Place, delivered.Position); Actor.React(PersonBeat.Thanks, delivered.Position + Vector3.Up, VoiceLine.Work);
                _game.StockChanged(delivered); _game.Notify($"Restocked {delivered.Product.Name}", "One visible object · one item available for sale");
                if (Next != null) StartNextCommand(); break;
        }
    }
    private void TalkToCustomer(float dt)
    {
        if (_customer is not { } customer || !GodotObject.IsInstanceValid(customer) || !customer.CanStartOwnerInteraction)
        { FinishInteraction("The customer has moved on."); return; }
        if (_work == Work.Chatting)
        {
            Actor.Face(customer.Position, dt);
            customer.Face(Actor.Position, dt);
            _timer -= dt;
            if (_timer <= 0) FinishInteraction(_offerDiscount ? "Personal discount offered" : "Customer reassured");
            return;
        }
        _conversationWait -= dt;
        _timer -= dt;
        if (_conversationWait <= 0) { FinishInteraction("She couldn't reach a good spot to talk."); return; }
        if (_timer > 0) return;
        _timer = .55f;
        if (customer.IsWalking) return;
        var distance = Actor.Position.DistanceTo(customer.Position);
        if (distance is >= .76f and <= 1.6f && _game.Navigation.IsSegmentClear(Actor.Position, customer.Position))
        {
            if (!customer.BeginOwnerConversation(Actor.Position, _offerDiscount))
            { FinishInteraction(_offerDiscount ? "No discount is available on this customer's purchase." : "You've already chatted with this customer."); return; }
            Actor.Stop();
            _work = Work.Chatting;
            _timer = 2.6f;
            _status = _offerDiscount ? "Offering a personal discount" : "Chatting about the shop";
            Actor.React(PersonBeat.Chat, customer.Position + Vector3.Up * 1.43f, _offerDiscount ? VoiceLine.Agree : VoiceLine.Greeting);
            _game.Hud.RefreshInspector();
            return;
        }
        var spot = _game.ConversationSpot(customer, Actor);
        if (spot is { } point && (!Actor.IsWalking || Actor.Destination is not { } goal || goal.DistanceTo(point) >= .18f))
            Actor.WalkTo(point);
    }

    private void EndConversation()
    {
        if (_customer is { } customer && GodotObject.IsInstanceValid(customer)) customer.FinishOwnerConversation();
        _customer = null;
    }

    private void FinishInteraction(string status)
    {
        EndConversation();
        Actor.Stop();
        ResetGesture();
        _work = Work.Idle;
        _status = "Ready · click floor to walk";
        _game.Notify(status);
        _game.Hud.RefreshInspector();
        StartNextCommand();
    }

    private void ResetGesture()
    { TradeGestures.Clear(Actor); Actor.Say("YOU"); }
    private void CloseCabinet()
    { if (_work == Work.Collecting && _game.State.SupplyPoint is { } source) _game.UseCabinet(source, 0); }
    private void ServeQueue(float dt)
    {
        if (!_checkoutRequested)
        {
            if (_work is Work.ToRegister or Work.Serving) { Actor.Stop(); ResetGesture(); _work = Work.Idle; }
            if (!Actor.IsWalking) _status = "Ready · click floor to walk";
            return;
        }
        _retryCheckout -= dt;
        if (Actor.ConsumeRouteFailure()) { _work = Work.Idle; _retryCheckout = 1; }
        if (_work == Work.Idle)
        {
            if (_retryCheckout > 0) return;
            if (_game.CashierSpot is not { } spot || !Actor.WalkTo(spot)) { _status = "Checkout route blocked"; _retryCheckout = 1; return; }
            _work = Work.ToRegister; _status = "Returning to checkout";
        }
        if (_work == Work.ToRegister && !Actor.IsWalking) { _work = Work.Serving; if (Register != null) _game.Registers.SetOpen(Register, true); }
        if (_work != Work.Serving || Register == null) return;
        var customer = _game.Registers.Head(OperatingRegisterId);
        if (customer == null) { Actor.Face(TradeGestures.LocalPoint(Register, Vector3.Back), dt); _status = "At checkout · waiting"; ResetGesture(); return; }
        _status = "Serving customers"; Actor.Say("Welcome in!");
        TradeGestures.Checkout(Actor, Register, customer.Position + Vector3.Up * 1.45f, customer.PaymentProgress, dt);
    }
    private void CarryTo(StoreItem item)
    {
        var point = _game.RestockingSpot(item, Actor);
        if (point is not { } stand) { TradeGestures.Clear(Actor); _work = Work.Idle; _timer = 1; _status = "Waiting for space at the display"; return; }
        if (!Actor.WalkTo(stand)) { Fail("She can't reach the empty display spot."); return; }
        _work = Work.Carrying; Actor.AttentionTarget = null; _status = $"Carrying {item.Product.Name}";
    }
    private void Fail(string message)
    {
        CloseCabinet(); _orders.Cancel(); Actor.Stop(); Actor.SetCargo(null); ResetGesture(); _work = Work.Idle;
        _game.Notify(message, "Any undelivered replacement has been refunded."); _game.Hud?.RefreshInspector();
        StartNextCommand();
    }
    public void MoveFromKey(Key key)
    {
        var direction = key switch { Key.I => Vector3.Forward, Key.K => Vector3.Back, Key.J => Vector3.Left, Key.L => Vector3.Right, _ => Vector3.Zero };
        if (direction.IsZeroApprox()) return;
        _keyRepeat = .18f; MoveTo(Actor.Position + direction.Rotated(Vector3.Up, _game.Camera.Yaw) * .8f);
    }
    private void HandleMovementKeys(float delta)
    {
        if (GetViewport().GuiGetFocusOwner() is LineEdit) return;
        _keyRepeat -= delta;
        var move = new Vector3((Input.IsPhysicalKeyPressed(Key.L) ? 1 : 0) - (Input.IsPhysicalKeyPressed(Key.J) ? 1 : 0), 0,
            (Input.IsPhysicalKeyPressed(Key.K) ? 1 : 0) - (Input.IsPhysicalKeyPressed(Key.I) ? 1 : 0));
        if (move.IsZeroApprox() || _keyRepeat > 0) return;
        _keyRepeat = .18f; MoveTo(Actor.Position + move.Normalized().Rotated(Vector3.Up, _game.Camera.Yaw) * .8f);
    }
}
