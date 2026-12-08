// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using Godot;

namespace BoomingStore;

public partial class StoreHud
{
    private Action? _refreshStoreOverview;

    internal void ShowStoreOverview()
    {
        if (_refreshStoreOverview != null) return;
        var (popup, body) = MarketDialog("Store overview");
        Action? update = null;
        var toolbar = new HBoxContainer();
        toolbar.AddThemeConstantOverride("separation", 7);
        body.AddChild(toolbar);
        var period = ReportPeriod.Day;
        int? selectedDay = null;
        var periods = new Dictionary<ReportPeriod, Button>();
        foreach (var option in Enum.GetValues<ReportPeriod>())
        {
            var tab = Button(option.ToString(), () => { period = option; update?.Invoke(); });
            tab.CustomMinimumSize = new(78, 34);
            toolbar.AddChild(tab);
            periods.Add(option, tab);
        }
        toolbar.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        var back = Button("‹", () =>
        {
            selectedDay = ReportDates.For(selectedDay ?? StoreClock.CalendarDay(_game.State), period).Start - 1;
            update?.Invoke();
        }, "Previous period");
        back.CustomMinimumSize = new(36, 34);
        back.ClipText = false;
        toolbar.AddChild(back);
        var datesText = Label("", 14, Accent);
        datesText.CustomMinimumSize = new(175, 0);
        datesText.HorizontalAlignment = HorizontalAlignment.Center;
        datesText.VerticalAlignment = VerticalAlignment.Center;
        toolbar.AddChild(datesText);
        var next = Button("›", () =>
        {
            var day = StoreClock.CalendarDay(_game.State);
            var following = ReportDates.For(selectedDay ?? day, period).End + 1;
            selectedDay = following >= ReportDates.For(day, period).Start ? null : following;
            update?.Invoke();
        }, "Next period");
        next.CustomMinimumSize = new(36, 34);
        next.ClipText = false;
        toolbar.AddChild(next);

        var metrics = new HBoxContainer();
        metrics.AddThemeConstantOverride("separation", 9);
        body.AddChild(metrics);
        var revenue = FinanceMetric(metrics, "REVENUE");
        var profit = FinanceMetric(metrics, "NET PROFIT");
        var cash = FinanceMetric(metrics, "NET CASH FLOW");

        var columns = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        columns.AddThemeConstantOverride("separation", 10);
        body.AddChild(columns);
        var earnings = FinanceColumn(columns, "Profit");
        var spending = FinanceColumn(columns, "Spending and cash");
        var gross = FinanceLine(earnings, "Gross profit", emphasized: true);
        var costOfSales = FinanceLine(earnings, "Cost of items sold", "Wholesale cost of units actually paid for by shoppers.");
        var wages = FinanceLine(earnings, "Staff wages accrued");
        var rent = FinanceLine(earnings, "Building rent", "Rent is due at midnight for the day just completed.");
        var training = FinanceLine(earnings, "Staff training");
        var stockLoss = FinanceLine(earnings, "Loss on removed merchandise");
        var transactions = FinanceLine(earnings, "Checkouts");
        var units = FinanceLine(earnings, "Units sold");

        var build = FinanceLine(spending, "Build and fixtures");
        var purchases = FinanceLine(spending, "Merchandise purchases");
        var restocking = FinanceLine(spending, "Restocking purchases");
        var refunds = FinanceLine(spending, "Restock refunds");
        var fixtureRecovery = FinanceLine(spending, "Fixture recoveries");
        var stockRecovery = FinanceLine(spending, "Merchandise recoveries");
        var payroll = FinanceLine(spending, "Wages paid");
        var rentPaid = FinanceLine(spending, "Rent paid");
        var owed = FinanceLine(spending, "Current wages owed", "Outstanding wages today, regardless of the period selected.");
        var rentOwed = FinanceLine(spending, "Current rent owed", "Outstanding rent today, regardless of the period selected.");

        var explanation = Wrap("Merchandise and restocking affect cash when purchased. Wholesale cost affects profit when an item sells. Net profit also includes wages, rent, training, and net build costs.", 13);
        body.AddChild(explanation);
        body.AddChild(Wrap($"Building rent is ${BuildingRent.DailyRate:N0} per in-game day, billed at midnight.", 13));
        var coverage = Wrap("", 12);
        body.AddChild(coverage);
        StoreState? lastStore = null;
        var lastDay = -1;
        var lastRevision = -1;
        update = Refresh;
        Refresh();
        _refreshStoreOverview = () =>
        {
            var store = _game.State;
            if (store == lastStore && StoreClock.CalendarDay(store) == lastDay && store.Finances.Revision == lastRevision) return;
            if (store != lastStore) selectedDay = null;
            Refresh();
        };
        popup.TreeExited += () => _refreshStoreOverview = null;
        popup.PopupCentered(new(855, 600));

        void Refresh()
        {
            var store = _game.State;
            var today = StoreClock.CalendarDay(store);
            var first = store.Finances.FirstDay;
            var date = ReportDates.For(Math.Clamp(selectedDay ?? today, first, today), period);
            var current = ReportDates.For(today, period);
            var totals = store.Finances.Sum(date);
            lastStore = store;
            lastDay = today;
            lastRevision = store.Finances.Revision;
            foreach (var (option, button) in periods) StyleButton(button, option == period);
            datesText.Text = period switch
            {
                ReportPeriod.Day => $"Day {date.Start + 1}",
                ReportPeriod.Week => $"Week {date.Start / 7 + 1} · Days {date.Start + 1}–{date.End + 1}",
                _ => $"Month {date.Start / 30 + 1} · Days {date.Start + 1}–{date.End + 1}"
            };
            back.Disabled = date.Start <= first;
            next.Disabled = date.Start >= current.Start;
            revenue.Text = Dollars(totals.Revenue);
            SignedMetric(profit, totals.NetProfit);
            SignedMetric(cash, totals.CashFlow);
            gross.Text = Dollars(totals.GrossProfit);
            costOfSales.Text = Dollars(totals.CostOfSales);
            wages.Text = Dollars(totals.Wages);
            rent.Text = Dollars(totals.Rent);
            training.Text = Dollars(totals.Training);
            stockLoss.Text = Dollars(totals.StockWriteOff);
            transactions.Text = totals.Transactions.ToString("N0");
            units.Text = totals.Units.ToString("N0");
            build.Text = Dollars(totals.Build);
            purchases.Text = Dollars(totals.Merchandise);
            restocking.Text = Dollars(totals.Restocking);
            refunds.Text = Dollars(totals.RestockRefunds);
            fixtureRecovery.Text = Dollars(totals.FixtureRecoveries);
            stockRecovery.Text = Dollars(totals.StockRecoveries);
            payroll.Text = Dollars(totals.WagesPaid);
            rentPaid.Text = Dollars(totals.RentPaid);
            rentOwed.Text = Dollars(store.RentPayable);
            owed.Text = Dollars(store.WagesPayable);
            coverage.Visible = store.Finances.Imported || date.Start < first;
            coverage.Text = $"Dated activity is available from Day {first + 1}. Earlier totals remain in your save.";
        }
    }

    private static string Dollars(decimal value) => value < 0 ? $"−${Math.Abs(value):N2}" : $"${value:N2}";

    private static void SignedMetric(Label label, decimal value)
    {
        label.Text = Dollars(value);
        label.AddThemeColorOverride("font_color", value < 0 ? new Color("f4a694") : new Color("c5e4cf"));
    }

    private static Label FinanceMetric(HBoxContainer parent, string title)
    {
        var panel = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        panel.AddThemeStyleboxOverride("panel", Box(Ink, 8));
        parent.AddChild(panel);
        var content = new VBoxContainer();
        panel.AddChild(content);
        content.AddChild(Label(title, 12, new("cbd4e5")));
        var value = Label("", 27, Paper);
        content.AddChild(value);
        return value;
    }

    private static VBoxContainer FinanceColumn(HBoxContainer parent, string heading)
    {
        var panel = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        panel.AddThemeStyleboxOverride("panel", Box(new Color("e9edf4"), 8));
        parent.AddChild(panel);
        var rows = new VBoxContainer();
        rows.AddThemeConstantOverride("separation", 5);
        panel.AddChild(rows);
        rows.AddChild(Label(heading, 17));
        rows.AddChild(new HSeparator());
        return rows;
    }

    private static Label FinanceLine(VBoxContainer parent, string label, string tooltip = "", bool emphasized = false)
    {
        var row = new HBoxContainer { CustomMinimumSize = new(0, 24), TooltipText = tooltip };
        parent.AddChild(row);
        var name = Label(label, 14, emphasized ? Ink : Muted);
        name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(name);
        var value = Label("", emphasized ? 16 : 14, Ink);
        value.CustomMinimumSize = new(115, 0);
        value.HorizontalAlignment = HorizontalAlignment.Right;
        row.AddChild(value);
        return value;
    }
}
