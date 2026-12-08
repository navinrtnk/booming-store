// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using Godot;

namespace BoomingStore;

internal static class NeighborhoodPreview
{
    public static async Task Run(StoreGame game)
    {
        var folder = ProjectSettings.GlobalizePath("res://.tools/neighborhood-review");
        Directory.CreateDirectory(folder);
        async Task Frames(int count)
        {
            for (var i = 0; i < count; i++) await game.ToSignal(game.GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        async Task Capture(string name)
        {
            await Frames(16);
            await game.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            var saved = game.GetViewport().GetTexture().GetImage().SavePng(Path.Combine(folder, name + ".png"));
            if (saved != Error.Ok) throw new IOException($"Screenshot {name} failed: {saved}");
        }
        async Task CloseDialog()
        {
            foreach (var dialog in game.Hud.FindChildren("*", "AcceptDialog", true, false)) dialog.QueueFree();
            await game.ToSignal(game.GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        var state = game.State;
        var table = state.StarterTable!;
        void Add(string id, float x, float z, StoreItem? support = null)
        {
            var p = Catalog.Get(id);
            var quote = NeighborhoodMarket.Quote(state, p);
            state.Items.Add(new()
            {
                Id = state.NextId++, Kind = id, X = x, Z = z, Y = support?.Product.Surface ?? 0, ParentId = support?.Id ?? 0,
                ForSale = true, PaidCost = quote, Price = NeighborhoodMarket.RoundMoney(NeighborhoodMarket.RivalPrice(state.Market!, p)!.Value * .95m), Color = 2
            });
            state.Cash -= quote;
            state.Finances.ForDay(0).Merchandise += quote;
        }
        var cabinet = new StoreItem { Id = state.NextId++, Kind = "stockroom", X = -2.24f, Z = -2.85f, Color = 2, Price = 480 };
        state.Items.Add(cabinet);
        state.Cash -= cabinet.UnitCost;
        state.Finances.ForDay(0).Build += cabinet.UnitCost;
        Add("tv43", .28f, table.Z, table);
        Add("sofa", -1.5f, 1.25f);
        game.Rebuild();
        game.Camera.ShowNeighborhood();
        game.Hud.ToggleChrome();
        game.SetSpeed(10);
        await Frames(160);
        game.SetSpeed(StoreGame.SlowSpeed);
        await Capture("neighborhood");
        game.Hud.ToggleChrome();
        game.Camera.Home();
        game.Select(state.Items.First(item => item.Kind == "tv43"));
        await Capture("shop");
        if (OS.GetCmdlineUserArgs().Contains("--morning"))
        {
            var build = game.Hud.FindChildren("*", "Button", true, false).OfType<Button>().Single(button => button.Text == "Build");
            build.EmitSignal(Button.SignalName.Pressed);
            await Capture("build-menu");
            ((PopupMenu)game.Hud.FindChild("BuildTools", true, false)).Hide();
            game.SetSpeed(0);
            game.SkipToMorning();
            await Capture("morning");
            var product = Catalog.Get("tv43");
            NeighborhoodMarket.RecordPriceChoice(game.State, product, wonByPlayer: false);
            game.Hud.RefreshStats();
            await Capture("news-alert");
            game.Hud.ShowNews();
            await Capture("news-history");
            await game.QuitCleanly();
            return;
        }
        game.Hud.ShowProductInfo(Catalog.Get("tv43"));
        await Capture("info");
        await CloseDialog();
        game.Hud.ShowSalesOverview();
        await Capture("sales");
        await CloseDialog();
        game.Staff.Hire(EmployeeRole.Sales);
        game.Staff.TrainSales(0);
        game.Staff.Hire(EmployeeRole.Restocking);
        game.Hud.ShowStaff();
        await Capture("sales-training");
        await CloseDialog();
        game.Hud.ToggleChrome();
        await Capture("compact");

        var tv = state.Items.First(item => item.Kind == "tv43");
        game.ToggleOpen(); game.Keeper.ServeCheckout();
        game.SetSpeed(8);
        var tapping = false;
        for (var i = 0; i < 1000 && !tapping; i++)
        {
            await Frames(1);
            tapping = game.Queue.Any(s => s.State == Shopper.Activity.Paying) && game.Keeper.Actor.GestureAmount > .55f;
        }
        if (tapping)
        {
            game.SetSpeed(0);
            game.Camera.ZoomTo(table.Position);
            game.Camera.AdjustAngles(2.1f, .20f, -.35f);
            await Capture("cashier-tablet");
        }
        game.SetSpeed(7);
        var sold = game.Queue.FirstOrDefault()?.Choice ?? tv;
        for (var i = 0; i < 130 && state.Sales == 0; i++) await Frames(1);
        if (sold.Stock == 0)
        {
            game.Keeper.Request(sold);
            for (var i = 0; i < 600; i++)
            {
                await Frames(1);
                if (game.FindChild("RightDoor", true, false) is not Node3D door || door.Rotation.Y < .85f) continue;
                game.SetSpeed(0);
                game.Camera.ZoomTo(cabinet.Position);
                await Capture("cabinet-pickup");
                break;
            }
        }
        game.Camera.ShowNeighborhood();
        game.Hud.ShowStoreOverview();
        await Capture("store-finances");
        await CloseDialog();
        if (OS.GetCmdlineUserArgs().Contains("--warning"))
        {
            game.NewStore();
            var soldItem = new StoreItem { Id = game.State.NextId++, Kind = "tv43", ForSale = true, Price = 690,
                ParentId = game.State.StarterTable!.Id, Z = game.State.StarterTable.Z, Y = .8f };
            game.State.Items.Add(soldItem);
            game.Rebuild();
            game.ToggleOpen();
            game.SetSpeed(10);
            for (var i = 0; i < 440; i++)
            {
                await Frames(1);
                var customer = game.Shoppers.FirstOrDefault(person => person.State == Shopper.Activity.Hesitating);
                if (customer == null) continue;
                game.SetSpeed(0);
                game.InspectShopper(customer);
                await Capture("customer-warning");
                break;
            }
        }
        GD.Print("NEIGHBORHOOD_PREVIEW completed");
        await game.QuitCleanly();
    }
}
