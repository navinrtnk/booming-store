// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using Godot;
using System.Text.Json.Nodes;

namespace BoomingStore;

internal static class LiveResumeChecks
{
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    internal static async Task WriteFixture(StoreGame game)
    {
        try
        {
            await SetUp(game);
            Require(game.Save(false), game.StatusDetail);
            GD.Print("LIVE_FIXTURE saved");
            await game.QuitCleanly();
        }
        catch (Exception error) { GD.PushError(error.ToString()); await game.QuitCleanly(1); }
    }

    internal static async Task VerifyStartup(StoreGame game)
    {
        try
        {
            var expected = StorePersistence.Load(game.SavePath).State?.Live ?? throw new InvalidOperationException("Missing live save.");
            Verify(game, expected, Require);
            await FinishPayment(game, Require);
            GD.Print("LIVE_RESUME verified on startup");
            await game.QuitCleanly();
        }
        catch (Exception error) { GD.PushError(error.ToString()); await game.QuitCleanly(1); }
    }

    internal static async Task Run(StoreGame game, Action<bool, string> check)
    {
        await SetUp(game);
        var before = game.Shoppers.ToArray();
        check(game.Save(false), game.StatusDetail);
        var expected = StorePersistence.Load(game.SavePath).State?.Live ?? throw new InvalidOperationException("Missing live save.");
        check(expected.Rivals.All(rival => rival.Visits.Length > 0) && expected.Shoppers.Length == 3, "The save needs active shops.");
        check(expected.Shoppers.Any(guest => guest.Activity == Shopper.Activity.Paying) &&
            expected.Shoppers.Any(guest => guest.Activity == Shopper.Activity.Queueing), "The fixture needs an active payment and a waiting shopper.");
        game.TryLoad(false);
        check(game.Shoppers.All(shopper => !before.Contains(shopper)), "Load reused objects from the previous scene.");
        Verify(game, expected, check);
        VerifyRecovery(game, check);
        await FinishPayment(game, check);

        game.ToggleOpen();
        game.SetSpeed(0);
        var remaining = game.Shoppers.Select(shopper => shopper.VisitId).ToArray();
        check(game.Save(false), game.StatusDetail);
        game.TryLoad(false);
        check(!game.Open && !game.CanOpen && game.Speed == 0 && game.Shoppers.Select(shopper => shopper.VisitId).SequenceEqual(remaining),
            "Reloading a closing shop should keep its remaining shoppers without reopening the doors.");
    }

    private static void VerifyRecovery(StoreGame game, Action<bool, string> check)
    {
        var path = Path.Combine(Path.GetDirectoryName(game.SavePath)!, "recovery-test", "store.json");
        var saved = StorePersistence.Load(game.SavePath).State!;
        StorePersistence.Save(path, saved);
        StorePersistence.Save(path, saved);
        var broken = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        broken["Live"]!["Queue"]![0] = ulong.MaxValue;
        File.WriteAllText(path, broken.ToJsonString());
        var backup = StorePersistence.Load(path);
        check(backup.Recovered && backup.State?.Live?.Queue.SequenceEqual(saved.Live!.Queue) == true,
            "An invalid live queue prevented fallback to the last good save.");
        broken.Remove("Live");
        broken["Schema"] = 6;
        var old = StoreState.Parse(broken.ToJsonString());
        check(old.Live == null && old.NextKeeperCommand == null && old.Cash == saved.Cash && old.WorldHours == saved.WorldHours,
            "A schema 6 save did not migrate its business data.");
    }

    private static async Task SetUp(StoreGame game)
    {
        game.NewStore();
        game.SetSpeed(4);
        var table = game.State.StarterTable!;
        var left = ElectronicsChecks.Add(game, "speaker", -.55f, table.Z, table, table.Product.Surface);
        var right = ElectronicsChecks.Add(game, "speaker", .55f, table.Z, table, table.Product.Surface);
        var floor = ElectronicsChecks.Add(game, "speaker", -2.15f, 2.15f);
        Require(game.Staff.Hire(EmployeeRole.Sales) && game.Staff.Summon(0), "Could not summon the test employee.");
        game.Staff.Actors.Single().PlaceAt(new(-2.12f, 0, -.8f));
        var showrooms = game.FindChildren("*", "Node3D", true, false).OfType<RivalShowroom>().ToArray();
        for (var i = 0; i < 1000 && showrooms.Any(showroom => showroom.ActiveVisitors == 0); i++)
            await game.ToSignal(game.GetTree(), SceneTree.SignalName.ProcessFrame);
        Require(showrooms.All(showroom => showroom.ActiveVisitors > 0), "Both rivals need shoppers.");
        game.ToggleOpen();
        Require(game.Open, game.StatusDetail);
        game.SetSpeed(0);
        game.Keeper.Actor.PlaceAt(CheckoutCoordinator.StaffSpot(table));
        Require(game.Keeper.ServeCheckout(table), "Owner could not claim the table register.");
        game.Registers.SetOpen(table, true);
        Shopper Add(int profile, Vector3 position)
        {
            var shopper = new Shopper(); game.AddChild(shopper); shopper.Build(game, profile); game.Shoppers.Add(shopper);
            shopper.PlaceAt(position);
            return shopper;
        }
        var paying = Add(58, CheckoutCoordinator.LineSpot(table, 0));
        Require(game.TakeItem(paying, left) && game.TakeItem(paying, right) && game.TryDiscountCart(paying), "Could not discount the test basket.");
        paying.QueueCart();
        var waiting = Add(59, CheckoutCoordinator.LineSpot(table, 1));
        Require(game.TakeItem(waiting, floor), "Could not fill the waiting basket.");
        waiting.QueueCart(); waiting.Morale.Advance(96, true);
        Require(game.Staff.SetRole(0, EmployeeRole.Restocking), "Could not assign the test employee.");
        game.SetSpeed(1);
        for (var i = 0; i < 110 && paying.PaymentProgress < .20f; i++)
            await game.ToSignal(game.GetTree(), SceneTree.SignalName.ProcessFrame);
        Require(paying.PaymentProgress is >= .20f and < .80f, "Could not suspend a partial payment.");
        var walking = Add(60, new(2, 0, 2.8f));
        Require(walking.WalkTo(new(2, 0, -.4f)), "Could not set up a moving shopper.");
        Require(game.Keeper.ApproachCustomer(waiting, discount: true), "Could not queue a customer-specific command.");
        game.Camera.ZoomTo(waiting.Position); game.Camera.AdjustAngles(.25f, -.10f, 2);
        game.Hud.ToggleChrome(); game.ToggleWalls();
        game.SetSpeed(0);
    }

    private static void Verify(StoreGame game, LiveStoreSave expected, Action<bool, string> check)
    {
        check(game.Open && game.Speed == 0 && game.Hud.Compact == expected.Compact && game.CutWalls == expected.CutWalls &&
            game.Camera.Capture() == expected.Camera, "Startup lost open/pause state, camera or compact UI.");
        check(game.Shoppers.Select(shopper => shopper.VisitId).SequenceEqual(expected.Shoppers.Select(shopper => shopper.Id)) &&
            game.Queue.Select(shopper => shopper.VisitId).SequenceEqual(expected.Queue), "Load changed shopper identities or queue order.");
        foreach (var (shopper, saved) in game.Shoppers.Zip(expected.Shoppers))
        {
            var actor = shopper.CaptureActor();
            check(actor.Appearance == saved.Actor.Appearance && actor.Position == saved.Actor.Position &&
                actor.Destination == saved.Actor.Destination && actor.Path.SequenceEqual(saved.Actor.Path) &&
                shopper.State == saved.Activity && shopper.Morale.WaitSeconds == saved.Wait &&
                game.CartCount(shopper) == saved.Cart.Lines.Length && game.CartValue(shopper) == saved.Cart.Lines.Sum(line => line.Price),
                "Load lost a shopper's appearance, route, morale or basket.");
            check(shopper.State != Shopper.Activity.Paying ||
                Math.Abs(shopper.PaymentProgress - (1 - saved.Timer / saved.PaymentDuration)) < .00001f && game.CanServe(shopper),
                "Load reset a payment or lost its cashier.");
        }
        var employee = game.Staff.Actors.Single().CaptureActor();
        check(employee.Position == expected.Staff.Single().Actor.Position && employee.Path.SequenceEqual(expected.Staff.Single().Actor.Path) &&
            game.Keeper.Next is { Kind: KeeperCommandKind.OfferDiscount } next &&
            next.ShopperId == expected.Queue[1] && game.Keeper.Actor.Position == expected.Owner.Actor.Position.Value,
            "Load lost a worker's route or the owner's next command.");
        foreach (var showroom in game.FindChildren("*", "Node3D", true, false).OfType<RivalShowroom>())
        {
            var actual = showroom.Capture(); var saved = expected.Rivals.Single(rival => rival.Store == actual.Store);
            check(actual.RandomState == saved.RandomState && actual.ArriveIn == saved.ArriveIn && actual.Queue.SequenceEqual(saved.Queue) &&
                actual.Visits.Select(visit => (visit.Actor.Appearance, visit.Actor.Position, visit.Stage, visit.Timer)).SequenceEqual(
                    saved.Visits.Select(visit => (visit.Actor.Appearance, visit.Actor.Position, visit.Stage, visit.Timer))),
                "Load reset a rival showroom.");
        }
    }

    private static async Task FinishPayment(StoreGame game, Action<bool, string> check)
    {
        var paying = game.Shoppers.Single(shopper => shopper.State == Shopper.Activity.Paying);
        var revenue = game.State.Revenue; var transactions = game.State.Transactions; var units = game.State.Sales;
        var expected = game.CartValue(paying);
        var hours = game.State.WorldHours;
        for (var i = 0; i < 8; i++) await game.ToSignal(game.GetTree(), SceneTree.SignalName.ProcessFrame);
        check(game.State.WorldHours == hours && game.CartValue(paying) == expected, "A paused save advanced during resume.");
        game.TogglePause();
        for (var i = 0; i < 400 && game.State.Transactions == transactions; i++)
            await game.ToSignal(game.GetTree(), SceneTree.SignalName.ProcessFrame);
        await game.ToSignal(game.GetTree(), SceneTree.SignalName.ProcessFrame);
        check(game.State.Transactions == transactions + 1 && game.State.Sales == units + 2 && game.State.Revenue == revenue + expected &&
            game.CartCount(paying) == 0 && game.Keeper.Next == null && game.Keeper.Capture().Customer == game.Queue[0].VisitId,
            $"The restored payment did not finish as expected. Transactions={game.State.Transactions - transactions}, units={game.State.Sales - units}, revenue={game.State.Revenue - revenue}/{expected}, next={game.Keeper.Next?.Kind}.");
    }
}
