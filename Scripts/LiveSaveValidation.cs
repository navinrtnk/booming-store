// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using System.Diagnostics.CodeAnalysis;

namespace BoomingStore;

internal static class LiveSaveValidation
{
    internal static void Check(StoreState state, IReadOnlyDictionary<int, StoreItem> items)
    {
        var live = state.Live!;
        Require(live.Camera != null && live.Owner != null && live.Shoppers != null && live.Queue != null &&
            live.Staff != null && live.StaffDelays != null && live.Rivals != null && live.Cabinets != null, "missing session data");
        Require(live.Speed is >= 0 and <= 4 && live.ResumeSpeed is > 0 and <= 4 &&
            !(live.Closing && state.WasOpen) && live.Profile >= 0 && live.NextShopperId is > 0 and < ulong.MaxValue &&
            live.CastCursor >= 0 && live.CastCursor < CharacterCast.VisitorIds.Count &&
            float.IsFinite(live.ArrivalTime) && float.IsFinite(live.ShopperChat) && live.Camera.Focus.IsValid &&
            float.IsFinite(live.Camera.Yaw) && live.Camera.Pitch is >= .22f and <= 1.35f &&
            live.Camera.Distance is >= 4 and <= 42, "clock, speed or camera");
        if (live.History is { } history)
        {
            Require(history.Undo != null && history.Redo != null && history.Undo.Length + history.Redo.Length <= 80, "edit history");
            foreach (var json in history.Undo.Concat(history.Redo))
            {
                Require(!string.IsNullOrEmpty(json), "edit snapshot");
                using var document = System.Text.Json.JsonDocument.Parse(json);
                Require(document.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object &&
                    !document.RootElement.TryGetProperty("Live", out _), "nested edit snapshot");
                StoreState.Parse(json);
            }
        }
        if (live.Build is { } build)
            Require(build.Tool is "select" or "place" or "move" or "floor" or "erase" or "wall" or "door" or "window" &&
                build.Category != null && build.Category.Length <= 32 && build.Color >= 0 && build.Color < Catalog.Colors.Length &&
                build.Floor is >= 0 and <= 2 && build.Shelf is >= 0 and <= 2 && build.Rotation is 0 or 90 or 180 or 270 &&
                (build.Placing == null || Catalog.Contains(build.Placing)) && (build.Tool != "place" || build.Placing != null) &&
                (build.Moving == 0 || items.ContainsKey(build.Moving)) && (build.Tool != "move" || build.Moving != 0) &&
                ValidPoint(build.WallStart), "build tool");

        Require(live.Shoppers.Length <= CustomerArrivals.Capacity && live.Queue.Length <= live.Shoppers.Length,
            "shopper capacity");
        var visits = new Dictionary<ulong, ShopperSave>();
        var appearances = new HashSet<int>();
        foreach (var shopper in live.Shoppers)
        {
            Require(shopper != null, "missing shopper");
            Actor(shopper.Actor);
            Require(shopper.Id > 0 && shopper.Id < live.NextShopperId && visits.TryAdd(shopper.Id, shopper) &&
                CharacterCast.IsVisitor(shopper.Actor.Appearance) && appearances.Add(shopper.Actor.Appearance) &&
                Enum.IsDefined(shopper.Activity) && Enum.IsDefined(shopper.Concern) && Enum.IsDefined(shopper.LastDeclined) &&
                (shopper.Choice == 0 || items.ContainsKey(shopper.Choice)) && ValidRegister(shopper.Register) &&
                shopper.Wait is >= 0 and <= 1_000_000 && shopper.BrowseGoal is >= 1 and <= 3 && shopper.BasketGoal is >= 1 and <= 3 &&
                shopper.DecisionRoll is >= 0 and <= 1 && shopper.PaymentDuration >= 0 &&
                (shopper.Activity != Shopper.Activity.Paying || shopper.PaymentDuration > 0 && shopper.Register != 0) &&
                shopper.Viewed != null && shopper.Viewed.All(Catalog.Contains) && shopper.Declined != null &&
                shopper.Declined.All(Catalog.Contains) && shopper.Picked != null && shopper.Picked.All(items.ContainsKey) &&
                ValidModel(shopper.Wanted) && ValidModel(shopper.Pitched) && ValidModel(shopper.Offered), "shopper");
            Require(shopper.Cart?.Lines != null && shopper.Cart.Lines.Length <= 3 &&
                shopper.Cart.Lines.All(line => line != null && items.TryGetValue(line.ItemId, out var item) && item.ForSale &&
                    line.Price is >= 1 and <= 99999 && line.Cost > 0 && line.Cost <= 99999) &&
                shopper.Cart.Lines.Select(line => line.ItemId).Distinct().Count() == shopper.Cart.Lines.Length, "cart");
        }
        bool Known(ulong id) => id == 0 || visits.ContainsKey(id);
        bool ValidRegister(int id) => id == 0 || items.TryGetValue(id, out var item) &&
            (item.Kind == "checkout" || item == state.StarterTable);
        Require(live.Queue.Distinct().Count() == live.Queue.Length && live.Queue.All(id => id != 0 && visits.ContainsKey(id)) &&
            visits.Values.Where(visit => visit.Activity == Shopper.Activity.Paying)
                .All(visit => live.Queue.FirstOrDefault(id => visits[id].Register == visit.Register) == visit.Id) &&
            (live.SelectedItem == 0 || items.ContainsKey(live.SelectedItem)) && Known(live.SelectedShopper) &&
            (state.NextKeeperCommand is not { TargetsShopper: true } command || Known(command.ShopperId) && command.ShopperId != 0),
            "queue or selection");

        Actor(live.Owner.Actor);
        Require(live.Owner.Actor.Appearance == -1 && Shopkeeper.ValidStage(live.Owner.Stage) && Known(live.Owner.Customer) &&
            live.Owner.Status != null && live.Owner.Status.Length <= 200, "owner task");
        var summoned = state.Employees.Where(employee => employee.Summoned).Select(employee => employee.Appearance);
        Require(live.Staff.All(worker => worker != null) &&
            live.Staff.Select(worker => worker.Appearance).Order().SequenceEqual(summoned.Order()), "employee roster");
        foreach (var worker in live.Staff)
        {
            Actor(worker.Actor);
            Require(worker.Actor.Appearance == worker.Appearance && EmployeeManager.ValidStage(worker.Stage) &&
                Known(worker.Customer) && Known(worker.Watching) && worker.Greeted != null && worker.Greeted.All(Known) &&
                ValidPoint(worker.Standby), "employee task");
        }
        Require(live.StaffDelays.Length <= 600 && live.StaffDelays.All(delay => delay != null && delay.ItemId > 0 &&
                double.IsFinite(delay.Until) && delay.Until >= 0) &&
            live.StaffDelays.Select(delay => delay.ItemId).Distinct().Count() == live.StaffDelays.Length &&
            live.Cabinets.Length <= items.Count && live.Cabinets.All(cabinet => cabinet != null &&
                items.TryGetValue(cabinet.ItemId, out var cabinetItem) && cabinetItem.Kind == "stockroom" &&
                cabinet.Target is >= 0 and <= 1 && cabinet.Angle is >= 0 and <= 1.26f), "cabinet or staff retry");

        Require(live.Rivals.Length == (state.Market == null ? 0 : 2) &&
            live.Rivals.All(rival => rival != null && Enum.IsDefined(rival.Store)) &&
            live.Rivals.Select(rival => rival.Store).Distinct().Count() == live.Rivals.Length, "rival stores");
        foreach (var rival in live.Rivals)
        {
            Actor(rival.Cashier); Actor(rival.Associate);
            Require(rival.Cashier.Appearance == (int)rival.Store * 2 &&
                (rival.Associate.Appearance == (int)rival.Store * 2 + 1 || rival.Associate.Appearance == 4 + (int)rival.Store) &&
                rival.Visits != null && rival.Visits.Length <= 6 && rival.Queue != null && rival.Tickets >= 0, "rival staff or traffic");
            var line = new HashSet<int>();
            foreach (var visit in rival.Visits)
            {
                Require(visit != null, "missing rival visit");
                Actor(visit.Actor);
                Require(CharacterCast.IsVisitor(visit.Actor.Appearance) && appearances.Add(visit.Actor.Appearance) &&
                    RivalShowroom.ValidStage(visit.Stage) && (visit.Display == null ? !RivalShowroom.UsesDisplay(visit.Stage) :
                    Catalog.Contains(visit.Display) && NeighborhoodMarket.Seller(Catalog.Get(visit.Display)) == rival.Store) &&
                    visit.Basket != null && visit.Basket.Length <= 3 && visit.Basket.All(entry => entry != null &&
                    Catalog.Contains(entry.Product) && entry.Price is >= 1 and <= 99999), "rival shopper");
                if (RivalShowroom.InLine(visit.Stage)) line.Add(visit.Actor.Appearance);
            }
            Require(rival.Queue.Length == line.Count && line.SetEquals(rival.Queue) &&
                (rival.Helping == -1 || CharacterCast.IsVisitor(rival.Helping)), "rival checkout line");
        }
    }

    private static void Actor(ActorSave actor)
    {
        Require(actor != null && actor.Position.IsValid && actor.RoutePosition.IsValid && actor.LaneOffset.IsValid &&
            actor.CargoPosition.IsValid && actor.HeadPose.IsValid && ValidPoint(actor.Destination) && ValidPoint(actor.Attention) &&
            ValidPoint(actor.Reach) && ValidPoint(actor.CarryTarget) && ValidPoint(actor.YieldSpot) && float.IsFinite(actor.Yaw) &&
            actor.Path != null && actor.Path.Length <= 2048 && actor.Path.All(point => point.IsValid) &&
            (actor.Path.Length == 0 || actor.Destination != null) && actor.Walk is >= 0 and <= 1 &&
            actor.CarryBlend is >= 0 and <= 1 && actor.Gesture is >= 0 and <= 1 &&
            actor.MoveSpeed >= 0 && actor.Remaining >= 0 && actor.Travel >= 0 && actor.Profile >= 0 &&
            actor.Expression != null && Enum.IsDefined(actor.Expression.Beat) && ValidPoint(actor.Expression.Focus) &&
            actor.Expression.Age is >= 0 and <= 60 && actor.Expression.Duration is >= .2f and <= 60 &&
            actor.Thought != null && actor.Thought.Length <= 200, "character pose or route");
    }

    private static bool ValidPoint(SavePoint? point) => point == null || point.Value.IsValid;
    private static bool ValidModel(string? model) => model == null || Catalog.Contains(model);
    private static void Require([DoesNotReturnIf(false)] bool condition, string field)
    {
        if (!condition) throw new InvalidDataException($"The saved session contains invalid {field}.");
    }
}
