// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using Godot;
namespace BoomingStore;

public enum EmployeeRole { Restocking, Sales, Cashier }
public sealed class EmployeeData
{
    public EmployeeRole Role { get; set; }
    public int TrainingLevel { get; set; }
    public bool Summoned { get; set; } = true;
    public bool ClockOutRequested { get; set; }
    public double ShiftHours { get; set; }
    public long PaidQuarters { get; set; }
    public float X { get; set; } = 1;
    public float Z { get; set; } = 3;
    public int RegisterId { get; set; }
    public bool RegisterManned { get; set; }
    public int Target { get; set; }
    public bool Collected { get; set; }
}
/// <summary>Persistent staff deliveries and independent physical actors.</summary>
public sealed class EmployeeManager(StoreGame game)
{
    private enum WorkStage { Idle, WalkingToSource, Collecting, Delivering, Placing, WalkingToRegister, Serving }
    private sealed class Worker(EmployeeData data, PersonActor actor)
    {
        public EmployeeData Data = data;
        public PersonActor Actor = actor;
        public float Timer, Retry;
        public WorkStage Stage;
        public Shopper? Conversation;
        public int ClearingDisplay;
        public Vector3? Standby;
    }
    private readonly List<Worker> _workers = [];
    private readonly Dictionary<int, double> _blockedUntil = [];
    public IEnumerable<PersonActor> Actors { get { foreach (var worker in _workers) yield return worker.Actor; } }
    internal string DebugStatus => string.Join("; ", _workers.Select(w => $"{w.Data.Role} target={w.Data.Target} register={w.Data.RegisterId} carrying={w.Data.Collected} stage={w.Stage} at={w.Actor.Position} to={w.Actor.Destination}"));
    public int HelpedCustomers { get; private set; }
    public bool Busy => _workers.Any(w => w.Data.Target != 0);
    internal bool UsingSupply => _workers.Any(w => w.Stage is WorkStage.WalkingToSource or WorkStage.Collecting);
    public bool Hire(EmployeeRole role)
    {
        if (!Enum.IsDefined(role) || game.State.Employees.Count >= 3) return false;
        var employee = new EmployeeData { Role = role, Summoned = false };
        if (role == EmployeeRole.Sales && !SalesTraining.Train(game.State, employee))
        { game.Notify("Level 1 sales training costs $1,000."); return false; }
        game.ClearEditHistory();
        game.State.Employees.Add(employee);
        game.Notify("Employee hired", $"Summon them from Staff to start their ${Payroll.HourlyRate:N0}/hour shift.");
        return true;
    }
    public bool TrainSales(int index)
    {
        if (index < 0 || index >= game.State.Employees.Count) return false;
        var employee = game.State.Employees[index];
        if (employee.Role != EmployeeRole.Sales || !SalesTraining.Train(game.State, employee)) return false;
        game.ClearEditHistory();
        if (ActorFor(employee) is { } actor) actor.Say($"Sales · L{employee.TrainingLevel}");
        game.Notify($"Sales training · Level {employee.TrainingLevel}", "$1,000 training paid.");
        return true;
    }
    public bool Summon(int index)
    {
        if (index < 0 || index >= game.State.Employees.Count) return false;
        var data = game.State.Employees[index]; if (data.Summoned) return false;
        game.ClearEditHistory(); data.Summoned = true; data.ClockOutRequested = false; data.ShiftHours = 0; data.PaidQuarters = 0; data.RegisterId = 0;
        data.X = game.Navigation.Entrance.X; data.Z = game.Navigation.Entrance.Z; Spawn(data); return true;
    }
    public bool ClockOut(int index)
    {
        if (index < 0 || index >= game.State.Employees.Count) return false;
        var data = game.State.Employees[index]; if (!data.Summoned) return false;
        game.ClearEditHistory(); data.ClockOutRequested = true;
        if (data.Target == 0 && !HasPayment(data)) FinishShift(_workers.Single(w => w.Data == data));
        return true;
    }
    private void FinishShift(Worker worker)
    {
        ReleaseConversation(worker);
        ReleaseRegister(worker);
        Payroll.EndShift(game.State, worker.Data); worker.Actor.StopVoice(); worker.Actor.QueueFree(); _workers.Remove(worker);
    }
    private void Spawn(EmployeeData data)
    {
        var actor = new PersonActor(); game.AddChild(actor); actor.Build(game, 2 + _workers.Count);
        var position = new Vector3(data.X, 0, data.Z);
        actor.PlaceAt(game.Navigation.CanStand(position) ? position : game.Navigation.Entrance);
        actor.Say(RoleLabel(data)); var worker = new Worker(data, actor);
        if (data.Role == EmployeeRole.Cashier && data.RegisterManned && game.Registers.Find(data.RegisterId) is { } register && actor.Position.DistanceTo(CheckoutCoordinator.StaffSpot(register)) < .18f) worker.Stage = WorkStage.Serving;
        _workers.Add(worker);
    }
    public void Bind()
    {
        foreach (var w in _workers) { ReleaseConversation(w); w.Actor.StopVoice(); w.Actor.QueueFree(); }
        _workers.Clear(); _blockedUntil.Clear(); foreach (var data in game.State.Employees.Where(e => e.Summoned)) Spawn(data);
    }
    public void Sync()
    { foreach (var w in _workers) { w.Data.X = w.Actor.Position.X; w.Data.Z = w.Actor.Position.Z; } }
    public bool SetRole(int index, EmployeeRole role)
    {
        if (index < 0 || index >= game.State.Employees.Count || !Enum.IsDefined(role)) return false;
        var data = game.State.Employees[index]; if (data.Target != 0 || HasPayment(data)) return false;
        if (role == EmployeeRole.Sales && data.TrainingLevel == 0 && !SalesTraining.Train(game.State, data))
        { game.Notify("Level 1 sales training costs $1,000."); return false; }
        game.ClearEditHistory(); if (_workers.FirstOrDefault(w => w.Data == data) is { } previous) ReleaseRegister(previous); data.Role = role;
        var worker = _workers.FirstOrDefault(w => w.Data == data);
        if (worker != null) { worker.Actor.Stop(); worker.Stage = WorkStage.Idle; worker.Retry = 0; ReleaseConversation(worker); worker.Standby = null; worker.ClearingDisplay = 0; TradeGestures.Clear(worker.Actor); worker.Actor.Say(RoleLabel(data)); }
        return true;
    }
    public bool Dismiss(int index)
    {
        if (index < 0 || index >= game.State.Employees.Count) return false;
        game.ClearEditHistory(); var data = game.State.Employees[index];
        var worker = _workers.FirstOrDefault(w => w.Data == data);
        if (worker != null)
        {
            Cancel(worker, game.State.Items.FirstOrDefault(i => i.Id == data.Target)); FinishShift(worker);
        }
        game.State.Employees.Remove(data); return true;
    }
    public void Tick(float dt)
    {
        if (dt <= 0) return;
        foreach (var w in _workers)
        {
            Payroll.Advance(game.State, w.Data, dt / StoreClock.SecondsPerHour);
            w.Retry -= dt;
            if (w.Data.ClockOutRequested && w.Data.Target == 0 && !HasPayment(w.Data)) continue;
            if (w.Data.Role == EmployeeRole.Cashier) Serve(w, dt); else if (w.Data.Role == EmployeeRole.Sales) Help(w, dt); else Restock(w, dt);
        }
        for (var index = _workers.Count - 1; index >= 0; index--)
        {
            var worker = _workers[index];
            if (worker.Data.ClockOutRequested && worker.Data.Target == 0 && !HasPayment(worker.Data)) FinishShift(worker);
        }
        Payroll.PayArrears(game.State);
        Sync();
    }
    public PersonActor? ActorFor(EmployeeData data) => _workers.FirstOrDefault(w => w.Data == data)?.Actor;
    public bool HasPayment(EmployeeData data)
    {
        if (data.RegisterId == 0) return false;
        foreach (var shopper in game.Queue)
            if (shopper.RegisterId == data.RegisterId && shopper.State == Shopper.Activity.Paying) return true;
        return false;
    }
    public PersonActor? CashierFor(Shopper shopper)
    {
        foreach (var worker in _workers)
        {
            var data = worker.Data;
            if (data.Role != EmployeeRole.Cashier || data.RegisterId == 0 || data.RegisterId != shopper.RegisterId ||
                worker.Stage != WorkStage.Serving || worker.Actor.IsWalking) continue;
            var register = game.Registers.Find(data.RegisterId);
            if (register == null || worker.Actor.Position.DistanceTo(CheckoutCoordinator.StaffSpot(register)) >= .18f) continue;
            var paying = shopper.State == Shopper.Activity.Paying;
            if ((register.CheckoutOpen || paying) && (!data.ClockOutRequested || paying) && game.Registers.Head(register.Id) == shopper)
                return worker.Actor;
        }
        return null;
    }
    public bool CanServe(Shopper shopper) => CashierFor(shopper) != null;
    private void ReleaseRegister(Worker worker)
    {
        var register = game.Registers.Find(worker.Data.RegisterId); worker.Data.RegisterId = 0; worker.Data.RegisterManned = false;
        if (register != null) game.Registers.SetOpen(register, false);
    }
    public void LayoutChanged()
    {
        foreach (var w in _workers)
            if (w.Data.RegisterId != 0 && game.Registers.Find(w.Data.RegisterId) == null) { w.Data.RegisterId = 0; w.Stage = WorkStage.Idle; w.Actor.Stop(); }
    }
    private void Serve(Worker worker, float dt)
    {
        var data = worker.Data;
        if (game.Registers.Find(data.RegisterId) is not { } register)
        {
            if (worker.Retry > 0 || data.ClockOutRequested) return;
            register = game.Registers.Available(worker.Actor); worker.Retry = 1;
            if (register == null) { worker.Actor.Say("Waiting for a register"); Idle(worker); return; }
            data.RegisterId = register.Id; data.RegisterManned = false; worker.Stage = WorkStage.Idle;
        }
        if (worker.Actor.ConsumeRouteFailure()) { ReleaseRegister(worker); worker.Stage = WorkStage.Idle; worker.Retry = 3; return; }
        if (worker.Stage == WorkStage.Idle)
        {
            if (!worker.Actor.WalkTo(CheckoutCoordinator.StaffSpot(register))) { ReleaseRegister(worker); worker.Retry = 3; return; }
            worker.Stage = WorkStage.WalkingToRegister;
        }
        if (worker.Stage == WorkStage.WalkingToRegister && !worker.Actor.IsWalking) { worker.Stage = WorkStage.Serving; data.RegisterManned = true; game.Registers.SetOpen(register, true); }
        if (worker.Stage != WorkStage.Serving) return;
        worker.Actor.Say(register.CheckoutOpen ? "Cashier · open" : "Cashier · closed");
        var customer = game.Registers.Head(register.Id);
        TradeGestures.Checkout(worker.Actor, register, customer?.Position + Vector3.Up * 1.4f, customer?.PaymentProgress ?? 0, dt);
    }
    private void Idle(Worker w)
    {
        if (w.Actor.IsWalking || w.Actor.Position.DistanceTo(game.Navigation.Entrance) > 1.2f) return;
        var spot = new Vector3(2 + _workers.IndexOf(w) * .7f, 0, 3);
        if (game.Navigation.CanReach(w.Actor.Position, spot)) w.Actor.WalkTo(spot);
    }
    private static string RoleLabel(EmployeeData employee) =>
        employee.Role == EmployeeRole.Sales ? $"Sales · L{employee.TrainingLevel}" : employee.Role.ToString();

    private void Help(Worker w, float dt)
    {
        if (w.Conversation is { } customer)
        {
            if (!GodotObject.IsInstanceValid(customer) || !customer.OpenToHelp || w.Actor.ConsumeRouteFailure() || w.Retry <= 0)
            {
                ReleaseConversation(w);
                w.Retry = 1;
            }
            else if (!w.Actor.IsWalking)
            {
                var distance = w.Actor.Position.DistanceTo(customer.Position);
                if (distance is >= .72f and <= 1.7f && game.Navigation.IsSegmentClear(w.Actor.Position, customer.Position))
                {
                    w.Actor.Face(customer.Position, dt);
                    if (customer.ReceiveHelp(w.Actor.Position, w.Data.TrainingLevel))
                    {
                        w.Actor.React(PersonBeat.Chat, customer.Position + Vector3.Up * 1.42f, VoiceLine.Greeting);
                        HelpedCustomers++;
                    }
                    ReleaseConversation(w);
                    w.Retry = 2.5f;
                }
                else { ReleaseConversation(w); w.Retry = 1; }
            }
            return;
        }
        if (w.Retry > 0) return;
        w.Retry = 2;
        var shoppers = game.Shoppers.Where(s => s.OpenToHelp &&
                (!s.WaitingForService || s.Morale.WaitSeconds >= 25) && _workers.All(other => other.Conversation != s))
            .OrderByDescending(s => s.AlertPriority)
            .ThenByDescending(s => s.WaitingForService ? s.Morale.WaitSeconds : 0)
            .ThenBy(s => s.Position.DistanceSquaredTo(w.Actor.Position));
        foreach (var shopper in shoppers)
        {
            if (shopper.IsWalking) continue;
            var spot = game.ConversationSpot(shopper, w.Actor);
            if (spot is not { } point || !w.Actor.WalkTo(point)) continue;
            w.Conversation = shopper;
            shopper.SetSalesResponse(true);
            w.Retry = 9;
            return;
        }
        Idle(w);
    }

    private static void ReleaseConversation(Worker worker)
    {
        if (worker.Conversation is { } shopper && GodotObject.IsInstanceValid(shopper)) shopper.SetSalesResponse(false);
        worker.Conversation = null;
    }

    private void Restock(Worker w, float dt)
    {
        var data = w.Data;
        if (data.Target == 0)
        {
            if (w.Retry > 0 || data.ClockOutRequested) return; w.Retry = 1;
            var empty = game.State.Items.FirstOrDefault(i => i.ForSale && i.Stock == 0 && (!_blockedUntil.TryGetValue(i.Id, out var until) || until <= game.State.WorldHours) && !(game.State.NextKeeperCommand is { Kind: KeeperCommandKind.Restock } next && next.ItemId == i.Id) && !game.State.RestockQueue.Contains(i.Id) && !game.State.Employees.Any(e => e.Target == i.Id));
            if (empty == null) { ReturnToSupply(w); return; }
            data.Target = empty.Id;
            w.Standby = null;
            w.ClearingDisplay = 0;
            w.Stage = WorkStage.Idle;
        }
        var item = game.State.Items.FirstOrDefault(i => i.Id == data.Target);
        if (item == null || item.Stock != 0 || w.Actor.ConsumeRouteFailure()) { Cancel(w, item); return; }
        if (w.Stage == WorkStage.Idle)
        {
            if (data.Collected) { if (w.Retry <= 0) DeliverRoute(w, item); return; }
            if (UsingSupply || game.Keeper.UsingSupply) return;
            var source = game.State.SupplyPoint;
            var point = source == null ? null : TradeGestures.SupplyApproach(game.Navigation, source, w.Actor.Position);
            if (point is { } approach && !game.HasPersonalSpace(w.Actor, approach, .78f)) return;
            if (point == null || !w.Actor.WalkTo(point.Value)) { Cancel(w, item); return; } w.Stage = WorkStage.WalkingToSource;
        }
        else if (w.Stage == WorkStage.WalkingToSource && !w.Actor.IsWalking)
        {
            if (!game.HasPersonalSpace(w.Actor, w.Actor.Position, .68f, includeDestinations: false)) return;
            w.Stage = WorkStage.Collecting; w.Timer = TradeGestures.PickupTime;
        }
        else if (w.Stage == WorkStage.Collecting)
        {
            w.Timer -= dt;
            if (game.State.SupplyPoint is not { } source) { Cancel(w, item); return; }
            game.UseCabinet(source, TradeGestures.Pickup(w.Actor, source, TradeGestures.PickupTime - w.Timer, dt));
            if (w.Timer > 0) return;
            game.UseCabinet(source, 0); TradeGestures.Clear(w.Actor);
            var quote = NeighborhoodMarket.Quote(game.State, item.Product);
            if (game.State.Cash < quote) { Cancel(w, item); return; }
            RestockOrders.Charge(game.State, item, quote); data.Collected = true; w.Actor.SetCargo(item.Product.Name);
            game.Audio.Play(ShopSound.Pickup, w.Actor.Position); DeliverRoute(w, item);
        }
        else if (w.Stage == WorkStage.Delivering && !w.Actor.IsWalking)
        {
            if (!game.HasPersonalSpace(w.Actor, w.Actor.Position, .70f, includeDestinations: false)) { DeliverRoute(w, item); return; }
            w.Stage = WorkStage.Placing; w.Timer = TradeGestures.PlacementTime;
        }
        else if (w.Stage == WorkStage.Placing)
        {
            if (!game.HasPersonalSpace(w.Actor, w.Actor.Position, .66f, includeDestinations: false)) { DeliverRoute(w, item); return; }
            w.Timer -= dt; TradeGestures.Placement(w.Actor, item, TradeGestures.PlacementTime - w.Timer, dt);
            if (w.Timer > 0 || item.ParentId == 0 && item.Kind != "rug" && game.People.Any(p => Math.Abs(p.Position.X - item.X) < item.Footprint.X / 2 + .18f && Math.Abs(p.Position.Z - item.Z) < item.Footprint.Y / 2 + .18f)) return;
            item.RestockNew(); TradeGestures.Clear(w.Actor); data.Target = 0; data.Collected = false; w.Actor.SetCargo(null);
            game.Audio.Play(ShopSound.Place, item.Position);
            game.StockChanged(item);
            w.ClearingDisplay = item.Id;
            w.Stage = WorkStage.Idle;
            w.Retry = 0;
            if (!data.ClockOutRequested) ReturnToSupply(w);
        }
    }
    private void ReturnToSupply(Worker worker)
    {
        var actor = worker.Actor;
        if (!actor.ConsumeRouteFailure() && worker.Standby is { } reserved &&
            (actor.IsWalking || actor.Position.DistanceTo(reserved) < .24f && CanWaitAt(worker, reserved, game.State.SupplyPoint))) return;
        worker.Standby = null;
        var source = game.State.SupplyPoint;
        var display = game.State.Items.FirstOrDefault(item => item.Id == worker.ClearingDisplay);
        var displayFloor = display == null ? Vector3.Zero : new Vector3(display.X, 0, display.Z);
        // Move to the supply side, keeping the cabinet doors and browsing spots free.
        var anchor = source?.Position ?? new Vector3(game.State.HalfWidth - .7f, 0, -game.State.HalfDepth + 1);
        var candidates = Enumerable.Range(0, ShopNavigation.Width * ShopNavigation.Depth)
            .Select(index => ShopNavigation.Point(new(index % ShopNavigation.Width, index / ShopNavigation.Width)))
            .Where(point => display == null || point.DistanceTo(displayFloor) >= 1.42f)
            .Where(point => CanWaitAt(worker, point, source))
            .OrderBy(point => point.DistanceSquaredTo(anchor) + .15f * point.DistanceSquaredTo(actor.Position));
        foreach (var point in candidates)
        {
            if (!game.Navigation.CanReach(actor.Position, point) || !actor.WalkTo(point)) continue;
            worker.Standby = point;
            worker.ClearingDisplay = 0;
            actor.Say("Restocking");
            break;
        }
    }

    private bool CanWaitAt(Worker worker, Vector3 point, StoreItem? source)
    {
        if (!game.Navigation.CanStand(point) || !game.HasPersonalSpace(worker.Actor, point, .85f) ||
            point.DistanceSquaredTo(game.Navigation.Entrance) < 1.7f * 1.7f ||
            _workers.Any(other => other != worker && other.Standby is { } reserved && point.DistanceTo(reserved) < .85f)) return false;
        if (source != null)
        {
            var local = (point - source.Position).Rotated(Vector3.Up, -Mathf.DegToRad(source.Rotation));
            var pickupLane = source.Kind == "stockroom" ? .82f : 1.25f;
            if (Math.Abs(local.X) < pickupLane && local.Z is > -.28f and < 2.25f) return false;
            if (source.Kind == "table" && local.X is > -1.12f and < .05f && local.Z is > -1.48f and < -.35f) return false;
        }
        foreach (var register in game.Registers.Registers)
        {
            if (point.DistanceTo(CheckoutCoordinator.StaffSpot(register)) < .86f) return false;
            var local = (point - register.Position).Rotated(Vector3.Up, -Mathf.DegToRad(register.Rotation));
            if (Math.Abs(local.X) < .63f && local.Z is > .6f and < 4.55f) return false;
        }
        return game.State.Items.All(item =>
            !item.ForSale || point.DistanceSquaredTo(new Vector3(item.X, 0, item.Z)) > 6.25f || !BlocksBrowsing(item, point));
    }

    private static bool BlocksBrowsing(StoreItem item, Vector3 point)
    {
        var local = (point - item.Position).Rotated(Vector3.Up, -Mathf.DegToRad(item.Rotation));
        return Math.Abs(local.X) < Math.Max(.66f, item.Product.Width / 2 + .18f) &&
            local.Z > -item.Product.Depth / 2 && local.Z < item.Product.Depth / 2 + 1.45f;
    }

    private void DeliverRoute(Worker w, StoreItem item)
    {
        var point = game.RestockingSpot(item, w.Actor); w.Actor.SetCargo(item.Product.Name);
        if (point is not { } stand) { TradeGestures.Clear(w.Actor); w.Stage = WorkStage.Idle; w.Retry = 1; return; }
        if (!w.Actor.WalkTo(stand)) { Cancel(w, item); return; }
        w.Stage = WorkStage.Delivering;
    }
    private void Cancel(Worker w, StoreItem? item)
    {
        if (w.Stage == WorkStage.Collecting && game.State.SupplyPoint is { } source) game.UseCabinet(source, 0);
        TradeGestures.Clear(w.Actor);
        if (item != null) _blockedUntil[item.Id] = game.State.WorldHours + .05;
        if (w.Data.Collected && item != null) RestockOrders.Refund(game.State, item);
        w.Data.Target = 0; w.Data.Collected = false; w.Standby = null; w.ClearingDisplay = 0; w.Actor.SetCargo(null); w.Actor.Stop(); w.Stage = WorkStage.Idle; w.Retry = 5;
    }
}
