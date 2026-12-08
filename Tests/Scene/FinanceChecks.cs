// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using Godot;

namespace BoomingStore;

internal static class FinanceChecks
{
    public static async Task Run(StoreGame game, Action<bool, string> check, Func<Task> frame)
    {
        game.SetSpeed(0);
        var initialCash = game.State.Cash;
        var bottom = game.Hud.FindChild("BottomBar", true, false) as Control ?? throw new InvalidOperationException("Missing bottom bar.");
        var buttons = bottom.FindChildren("*", "Button", true, false).OfType<Button>().ToArray();
        var build = buttons.Single(button => button.Text == "Build");
        build.EmitSignal(Button.SignalName.Pressed);
        var menu = (PopupMenu)game.Hud.FindChild("BuildTools", true, false);
        check(menu.Visible && menu.Position.Y < build.GetScreenTransform().Origin.Y, "The Build menu must open above the bottom bar.");
        menu.Hide();
        menu.EmitSignal(PopupMenu.SignalName.IndexPressed, 7);
        check(bottom.Size.Y <= 60 && buttons.All(button => !button.Text.Contains("Follow")) && game.Tool == "floor" && game.FloorStyle == 1,
            "The compact bottom bar must keep floor tools accessible through Build and remove the Follow panel.");
        var screen = game.Camera.UnprojectPosition(new Vector3(.5f, 0, .5f));
        game._UnhandledInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = screen });
        check(game.State.Cash == initialCash - 8 && game.State.Finances.Sum(new(0, 0)).Build == 8, "Floor painting did not record construction spending.");
        game.Undo();
        check(game.State.Cash == initialCash && game.State.Finances.Sum(new(0, 0)).Build == 0, "Undo left a construction charge in the report.");
        game.Redo();
        check(game.State.Finances.Sum(new(0, 0)).Build == 8, "Redo did not restore the construction charge.");
        game._UnhandledInput(new InputEventKey { Keycode = Key.O, Pressed = true });
        var popup = game.Hud.FindChildren("*", "AcceptDialog", true, false).OfType<AcceptDialog>().SingleOrDefault(window => window.Title == "Store overview");
        check(popup != null, "The Overview shortcut did not open the report.");
        if (popup == null) throw new InvalidOperationException("Missing report.");
        await frame();
        Label[] Labels() => popup.FindChildren("*", "Label", true, false).OfType<Label>().ToArray();
        check(Labels().Any(label => label.Text == "Day 1") && Labels().Count(label => label.Text.Contains("8.00")) >= 3,
            "The daily report did not display the charge in profit and cash flow.");
        foreach (var name in new[] { "Week", "Month" })
        {
            var tab = popup.FindChildren("*", "Button", true, false).OfType<Button>().Single(button => button.Text == name);
            tab.EmitSignal(Button.SignalName.Pressed);
            check(Labels().Any(label => label.Text.StartsWith(name + " 1")), $"{name} filter did not render the calendar period.");
        }
        popup.QueueFree();
        await frame();
        check(game.Save(false) && StorePersistence.Load(game.SavePath).State?.Finances.Sum(new(0, 0)).Build == 8,
            "The dated charge did not survive a save.");
        game.State.WorldHours = 24 - .00001;
        game.SetSpeed(StoreGame.SlowSpeed);
        for (var i = 0; i < 16 && StoreClock.CalendarDay(game.State) == 0; i++) await frame();
        check(!game.Open && game.State.Cash == initialCash - 8 - BuildingRent.DailyRate,
            "The midnight rent was not charged while the shop was closed.");
        check(game.State.Finances.Sum(new(0, 0)).Rent == BuildingRent.DailyRate &&
            game.State.Finances.Sum(new(1, 1)).RentPaid == BuildingRent.DailyRate,
            "The midnight invoice and cash payment were not recorded.");
        game.SetSpeed(0);
        check(game.Staff.Hire(EmployeeRole.Restocking), "Could not create an employee for role assignment.");
        game.Hud.ShowStaff();
        await frame();
        var assign = game.Hud.FindChildren("*", "Button", true, false).OfType<Button>()
            .SingleOrDefault(button => button.Text == "Assign to Sales");
        check(assign is { Visible: true, Disabled: false, ClipText: false } && assign.Size.X > 90,
            "Assign to Sales must reserve enough space to show its label.");
        var before = game.State.Cash;
        assign!.EmitSignal(Button.SignalName.Pressed);
        await frame();
        check(game.State.Employees[0].Role == EmployeeRole.Sales && game.State.Cash == before - SalesTraining.LevelCost,
            "The Sales button did not reassign the worker and charge for first-time training.");
        foreach (var dialog in game.Hud.FindChildren("*", "AcceptDialog", true, false)) dialog.QueueFree();
        await frame();
        var morning = buttons.Single(button => button.Text == "Skip to 7 AM");
        check(game.Staff.Summon(0), "Could not clock in the employee for the morning-skip check.");
        game.Hud.RefreshStats();
        var hour = game.State.WorldHours;
        check(morning.Disabled && !game.SkipToMorning() && game.State.WorldHours == hour,
            "The skip advanced time with staff still working.");
        check(game.Staff.ClockOut(0), "Could not clock out the employee for the morning-skip check.");
        game.Hud.RefreshStats();
        var cash = game.State.Cash;
        check(!morning.Disabled, "The bottom shortcut remained disabled after staff clocked out.");
        morning.EmitSignal(Button.SignalName.Pressed);
        check(game.State.WorldHours == 31 && !game.Open && game.Speed == 0 && game.State.Cash == cash,
            "Skipping before dawn should advance to this morning and preserve pause, store status and cash.");
        check(morning.Disabled && !game.SkipToMorning() && game.State.WorldHours == 31,
            "Pressing skip again at 7 AM should not charge for another day.");
        game.State.WorldHours = 47;
        game._UnhandledInput(new InputEventKey { Keycode = Key.N, Pressed = true });
        var savedMorning = StorePersistence.Load(game.SavePath).State;
        check(game.State.WorldHours == 55 && !game.Open && game.State.Cash == cash - BuildingRent.DailyRate &&
            savedMorning?.WorldHours == 55 && savedMorning.RentTotalPaid == 2 * BuildingRent.DailyRate,
            "The overnight shortcut must autosave and charge exactly one additional rent bill.");
        game.NewStore();
        game.SetSpeed(StoreGame.SlowSpeed);
    }
}
