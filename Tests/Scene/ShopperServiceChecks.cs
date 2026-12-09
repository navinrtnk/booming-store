// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using Godot;

namespace BoomingStore;

internal static class ShopperServiceChecks
{
    public static async Task Run(StoreGame game, Action<bool, string> check, Func<Task> frame)
    {
        game.NewStore();
        await frame();
        var shop = game.State;
        var table = shop.StarterTable!;
        StoreItem AddTv(float x)
        {
            var tv = new StoreItem { Id = shop.NextId++, ForSale = true, Kind = "tv32",
                Price = 200, X = x, Y = table.Product.Surface, Z = table.Z, ParentId = table.Id };
            shop.Items.Add(tv);
            return tv;
        }
        var left = AddTv(-.54f);
        var right = AddTv(.54f);
        game.Rebuild();
        game.ToggleOpen();
        check(game.Open, "The shared TV display could not open.");
        game.SetSpeed(StoreGame.SlowSpeed);
        Shopper Visitor(float x, int profile)
        {
            var visitor = new Shopper();
            game.AddChild(visitor);
            visitor.Build(game, profile);
            visitor.PlaceAt(new(x, 0, 2.1f));
            game.Shoppers.Add(visitor);
            return visitor;
        }
        bool Browsing(Shopper person) => person.State == Shopper.Activity.Browsing;
        async Task Until(Func<bool> condition, int limit = 1100)
        {
            for (var i = 0; i < limit && !condition(); i++) await frame();
        }
        var first = Visitor(-1.1f, 32);
        await Until(() => Browsing(first));
        var second = Visitor(1.26f, 34);
        await Until(() => Browsing(second));
        check(Browsing(first) && Browsing(second) && first.Choice != second.Choice &&
            first.Position.Z > table.Z && second.Position.Z > table.Z,
            $"Two shoppers should view the two matching TVs from the front. {first.State} and {second.State}");

        var sold = second.Choice!;
        sold.Stock = 0;
        game.StockChanged(sold);
        var duplicate = sold == left ? right : left;
        await Until(() => second.Choice == duplicate && Browsing(second));
        check(second.Choice == duplicate && second.Position.DistanceTo(first.Position) >= .52f && second.Position.Z > duplicate.Z,
            "The shopper did not share the front of the matching in-stock TV.");
        var exchangeStarted = first.SocialCooldown > 0 && second.SocialCooldown > 0 || game.TalkAmongShoppers();
        check(exchangeStarted && first.SocialCooldown > 0 && second.SocialCooldown > 0,
            "Two shoppers looking at the same TV should exchange a brief reaction.");

        duplicate.Stock = 0;
        game.StockChanged(duplicate);
        await Until(() => second.State == Shopper.Activity.WaitingForStock && !second.IsWalking);
        check(second.State == Shopper.Activity.WaitingForStock && second.Position.Z > table.Z, "The shopper did not wait in front of an empty display.");
        second.Morale.Advance(63, true, waitingForStock: true);
        check(second.Morale.Mood == CustomerMood.Neutral, "Waiting for restock did not reduce morale.");
        var before = shop.Cash;
        check(game.Staff.Hire(EmployeeRole.Sales) && game.Staff.TrainSales(0) && game.Staff.Summon(0) &&
            shop.Cash == before - SalesTraining.LevelCost * 2, "Sales training or shift setup charged the wrong amount.");
        await Until(() => second.Morale.Mood == CustomerMood.Happy);
        check(second.Morale.Mood == CustomerMood.Happy && game.Staff.HelpedCustomers > 0,
            $"A trained employee did not reassure the waiting shopper. {second.State} at {second.Position}, morale {second.Morale.Mood} ({second.Morale.WaitSeconds:F1}s, open to help {second.OpenToHelp}, walking {second.IsWalking}). Other shopper {first.State} at {first.Position}. Helped {game.Staff.HelpedCustomers}. {game.Staff.DebugStatus}");

        duplicate.Stock = 1;
        game.StockChanged(duplicate);
        await Until(() => second.Choice == duplicate && Browsing(second));
        check(second.Choice == duplicate && Browsing(second), "A waiting shopper did not return to the replenished TV.");
        duplicate.Stock = 0;
        game.StockChanged(duplicate);
        await Until(() => second.State == Shopper.Activity.WaitingForStock);
        second.Morale.Advance(44, true, waitingForStock: true);
        var waitBeforeChat = second.Morale.WaitSeconds;
        var click = game.Camera.UnprojectPosition(second.Position + Vector3.Up * 1.39f);
        game._UnhandledInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = click });
        check(game.SelectedShopper == second, "Clicking a customer did not open their actions.");
        check(game.Keeper.ApproachCustomer(second, false), "The owner could not approach to chat.");
        await Until(() => !second.CanChatWithOwner && second.InOwnerConversation);
        check(second.InOwnerConversation && second.Morale.WaitSeconds < waitBeforeChat,
            "The owner's chat did not improve the shopper's morale.");
        await Until(() => !second.InOwnerConversation);
        check(game.Keeper.ApproachCustomer(second, true), "The owner could not approach to offer a discount.");
        await Until(() => second.InOwnerConversation);
        check(second.InOwnerConversation && second.PriceFor(duplicate) == 190 && duplicate.Price == 200,
            "An in-person discount should affect only that shopper's purchase.");
        await Until(() => !second.InOwnerConversation);
        check(!second.CanReceiveOffer, "A shopper could stack owner discounts.");
        var toWarning = Math.Max(0, 145 - second.Morale.WaitSeconds) / 1.5;
        second.Morale.Advance(toWarning, true, waitingForStock: true);
        await frame(); await frame();
        check(second.CurrentConcern == Shopper.Concern.StockWait && second.AlertPriority >= 2,
            "A stock waiter should show a reason before walking out.");
        second.Morale.Advance(180, true, waitingForStock: true);
        await frame(); await frame();
        check(second.State is Shopper.Activity.Leaving or Shopper.Activity.Exiting, "An impatient stock waiter did not give up and walk out.");
        await ShopperWarningChecks.Run(game, check, frame);
    }
}
