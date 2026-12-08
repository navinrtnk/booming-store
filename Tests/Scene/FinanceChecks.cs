// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using Godot;

namespace BoomingStore;

internal static class FinanceChecks
{
    public static async Task Run(StoreGame game, Action<bool, string> check, Func<Task> frame)
    {
        game.SetSpeed(0);
        var initialCash = game.State.Cash;
        game.SetFloor(1);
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
        game.NewStore();
        game.SetSpeed(StoreGame.SlowSpeed);
    }
}
