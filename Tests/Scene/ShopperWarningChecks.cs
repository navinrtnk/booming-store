// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using Godot;

namespace BoomingStore;

internal static class ShopperWarningChecks
{
    public static async Task Run(StoreGame game, Action<bool, string> check, Func<Task> frame)
    {
        game.NewStore();
        await frame();
        var shop = game.State;
        var table = shop.StarterTable!;
        var tv = new StoreItem { Id = shop.NextId++, Kind = "tv43", ParentId = table.Id, Z = table.Z,
            Y = table.Product.Surface, Price = 15000, ForSale = true };
        shop.Items.Add(tv);
        game.Rebuild();
        game.ToggleOpen();
        GD.Seed(91);
        var shopper = new Shopper();
        game.AddChild(shopper);
        shopper.Build(game, 56);
        shopper.PlaceAt(new(.38f, 0, 2.2f));
        game.Shoppers.Add(shopper);
        game.SetSpeed(3);

        for (var i = 0; i < 900 && shopper.State != Shopper.Activity.Hesitating; i++) await frame();
        check(shopper.State == Shopper.Activity.Hesitating && shopper.CurrentConcern == Shopper.Concern.Price &&
            shopper.ConcernDetail.Contains("cheaper next door"), "Price hesitation did not identify the rival gap before departure.");
        for (var i = 0; i < 84; i++) await frame();
        var button = game.Hud.FindChildren("*", "Button", true, false).OfType<Button>().SingleOrDefault(b => b.Text.Contains("Price concern"));
        check(button is { Visible: true }, "The customer warning was not visible in the HUD.");
        button!.EmitSignal(Button.SignalName.Pressed);
        check(game.SelectedShopper == shopper, "Clicking the warning did not focus the relevant customer's actions.");

        check(game.Staff.Hire(EmployeeRole.Sales) && game.Staff.Summon(0), "Could not start a salesperson on shift.");
        var assisted = game.Staff.HelpedCustomers;
        for (var i = 0; i < 570 && game.Staff.HelpedCustomers == assisted; i++) await frame();
        check(game.Staff.HelpedCustomers > assisted && shopper.State == Shopper.Activity.Hesitating,
            "An available salesperson did not respond to the hesitant shopper.");
        check(game.CartCount(shopper) == 0, "Sales assistance overrode a substantial rival price gap.");

        // The same shopper reconsidering the same item sees the updated price.
        game.Select(tv);
        game.SetPrice(2);
        for (var i = 0; i < 300 && game.CartCount(shopper) == 0; i++) await frame();
        check(game.CartCount(shopper) == 1 && shopper.CurrentConcern == Shopper.Concern.None,
            "A competitive price did not resolve the active price concern.");
        game.NewReviewStore();
    }
}
