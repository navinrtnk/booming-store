// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using Godot;

namespace BoomingStore;

internal static class NeighborhoodChecks
{
    public static async Task Run(StoreGame game, Action<bool, string> check, Func<Task> frame)
    {
        var state = game.State;
        var table = state.StarterTable;
        check(state.Market != null && state.Cash == 5000 && state.Employees.Count == 0 && state.Items.Count == 1 && table != null,
            "The neighborhood shop should start with $5,000, one table, no goods and no employees.");
        check(table != null && game.Checkout == table && state.SupplyPoint == table && game.Registers.Find(table.Id) == table,
            "The starting table cannot be used for checkout and restocking.");
        check(game.FindChild("ElectronicsRival", true, false) != null && game.FindChild("FurnitureRival", true, false) != null,
            "Both rival storefronts should be present.");
        game.Camera.SetView(3);
        check(game.Camera.Distance > 30, "Neighborhood camera did not frame rival stores.");
        game.Camera.Home();
        var showrooms = game.FindChildren("*", "Node3D", true, false).OfType<RivalShowroom>().ToArray();
        check(showrooms.Length == 2 && showrooms.All(shop => shop.ActiveStaff == 2), "Both rival shops should have a cashier and a sales associate.");
        game.SetSpeed(4);
        for (var i = 0; i < 2300 && showrooms.Any(shop => shop.PurchasedDepartures == 0); i++) await frame();
        check(!game.Open && showrooms.All(shop => shop.ReachedShopFloor >= 2 && shop.PurchasedDepartures > 0),
            "Both rivals should attract visitors, ring up purchases, and have shoppers leave while the owner is closed.");
        check(state.Market!.RecordedTrade.Count == 2 && state.Market.RecordedTrade.Values.All(trade => trade.Transactions > 0 && trade.Revenue > trade.Cost),
            "Visible rival checkouts did not settle independent store sales.");
        var savedSales = state.Market!.RecordedTrade.Values.Sum(trade => trade.Transactions);
        var previousHour = state.WorldHours;
        state.WorldHours = 23;
        for (var i = 0; i < 1800 && showrooms.Any(shop => shop.ActiveVisitors != 0 || shop.ActiveStaff != 0); i++) await frame();
        check(showrooms.All(shop => shop.ActiveVisitors == 0 && shop.ActiveStaff == 0), "Closed rivals should let the last shoppers finish and then clear the floor.");
        check(state.Market.RecordedTrade.Values.Sum(trade => trade.Transactions) >= savedSales, "Closing erased rival receipts.");
        state.WorldHours = previousHour;
        game.SetSpeed(StoreGame.SlowSpeed);
        game.Hud.ShowProductInfo(Catalog.Get("tv43"));
        check(game.Hud.FindChildren("*", "AcceptDialog", true, false).OfType<AcceptDialog>().Any(window => window.Title.Contains("43-inch")),
            "The product comparison did not open.");
        foreach (var dialog in game.Hud.FindChildren("*", "AcceptDialog", true, false)) dialog.QueueFree();
        await frame();

        if (table == null) throw new InvalidOperationException("Missing starter table.");
        var tv = Catalog.Get("tv43");
        var item = new StoreItem
        {
            Id = state.NextId++, Kind = tv.Id, ParentId = table.Id, X = .15f, Z = table.Z,
            Y = table.Product.Surface, Price = tv.Price, ForSale = true, PaidCost = NeighborhoodMarket.Quote(state, tv)
        };
        check(StoreLayout.CanPlace(state, item), "The starter table must fit a TV.");
        state.Items.Add(item);
        state.Cash -= item.UnitCost;
        game.Rebuild();
        game.Select(item);
        var offer = NeighborhoodMarket.RivalPrice(tv, state.WorldHours)!.Value;
        var targetPrice = NeighborhoodMarket.RoundMoney(offer * .95m);
        game.SetPrice(targetPrice);
        check(item.Price == targetPrice && item.Price > item.UnitCost, "The starter price should support a profitable undercut.");
        game.ToggleOpen();
        check(game.Open, "The starter shop could not open with one TV and only a table.");
        var layoutRevision = game.Navigation.Revision;
        game.Keeper.ServeCheckout(table);
        game.SetSpeed(4);
        var entered = false;
        var leftWithPurchase = false;
        Shopper? first = null;
        for (var i = 0; i < 6200 && (!leftWithPurchase || state.Sales == 0); i++)
        {
            await frame();
            first ??= game.Shoppers.FirstOrDefault();
            if (first != null && GodotObject.IsInstanceValid(first))
                entered |= first.Position.DistanceTo(game.Navigation.ArrivalSpot) < .23f;
            leftWithPurchase |= game.Shoppers.Any(shopper => shopper.State == Shopper.Activity.Exiting &&
                shopper.Destination is { } goal && goal.DistanceTo(game.Navigation.Entrance) > 1);
        }
        check(entered && leftWithPurchase, "A visitor did not walk through the entrance and out onto the sidewalk.");
        check(state.Sales == 1 && state.Market!.OwnerSales.GetValueOrDefault(tv.Id) == 1,
            $"The checkout table did not settle a model sale. {game.Status} {game.Keeper.Status}");

        game.Keeper.Request(item);
        for (var i = 0; i < 800 && game.Keeper.Busy; i++) await frame();
        check(game.Navigation.Revision == layoutRevision, "Opening a register, checkout, or table stock unnecessarily rebuilt navigation.");
        check(item.Stock == 1, $"The owner could not deliver a replacement from the table. {game.Status}");
        check(game.Save(false), "The neighborhood store did not save.");
        var restored = StorePersistence.Load(game.SavePath).State;
        check(restored?.Market?.RecordedTrade.Count == 2, "Rival receipts were lost when saving.");
        var report = restored!.Finances.Sum(ReportDates.For(StoreClock.CalendarDay(restored), ReportPeriod.Day));
        check(report.Transactions == 1 && report.Units == 1 && report.Revenue == state.Revenue &&
            report.CostOfSales == state.CostOfSales && report.Restocking == item.UnitCost,
            "A real checkout and physical restock did not reach the daily report.");
        check(restored?.Market?.OwnerSales.GetValueOrDefault(tv.Id) == 1 && restored?.Items.Single(i => i.Kind == tv.Id).UnitCost == item.UnitCost,
            "Market units and settled stock cost did not survive saving.");
        await ShopperServiceChecks.Run(game, check, frame);
        game.NewReviewStore();
        game.SetSpeed(StoreGame.SlowSpeed);
        await frame();
    }
}
