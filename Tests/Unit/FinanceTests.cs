// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using Xunit;

namespace BoomingStore.Tests;

public class FinanceTests
{
    [Fact]
    public void InventoryPurchasesGoToCashFlowAndOnlySoldStockReducesProfit()
    {
        var item = Fixtures.Item("tv43");
        item.PaidCost = 400m;
        var store = Fixtures.Shop(item);
        var report = store.Finances.ForDay(0);
        report.Merchandise = 400m;
        report.Build = 25m;
        report.Wages = 60m;
        report.WagesPaid = 60m;
        var trading = new StoreTrading(store);
        Assert.True(trading.TryReserve(1, item));
        Assert.Equal(0m, report.Revenue);
        Assert.Equal(-85m, report.NetProfit);
        Assert.Equal(-485m, report.CashFlow);
        Assert.NotNull(trading.Checkout(1));
        Assert.Null(trading.Checkout(1));
        var orders = new RestockOrders(store);
        Assert.True(orders.Enqueue(item) && orders.Collect());
        Assert.NotNull(orders.Deliver());
        Assert.Equal(1, report.Transactions);
        Assert.Equal(1, report.Units);
        Assert.Equal(449m, report.Revenue);
        Assert.Equal(400m, report.CostOfSales);
        Assert.Equal(49m, report.GrossProfit);
        Assert.Equal(-36m, report.NetProfit);
        Assert.Equal(-306m, report.CashFlow);
    }

    [Fact]
    public void RollsOverAtMidnightAndGroupsSevenAndThirtyDayCalendarPeriods()
    {
        var store = new StoreState();
        store.Finances.ForDay(0).Revenue = 10;
        store.Finances.ForDay(6).Revenue = 20;
        store.Finances.ForDay(7).Revenue = 30;
        store.Finances.ForDay(29).Revenue = 40;
        store.Finances.ForDay(30).Revenue = 50;
        Assert.Equal(20, store.Finances.Sum(ReportDates.For(6, ReportPeriod.Day)).Revenue);
        Assert.Equal(30, store.Finances.Sum(ReportDates.For(6, ReportPeriod.Week)).Revenue);
        Assert.Equal(30, store.Finances.Sum(ReportDates.For(7, ReportPeriod.Week)).Revenue);
        Assert.Equal(100, store.Finances.Sum(ReportDates.For(29, ReportPeriod.Month)).Revenue);
        Assert.Equal(50, store.Finances.Sum(ReportDates.For(30, ReportPeriod.Month)).Revenue);
        store.WorldHours = 23.99;
        Assert.Equal(0, StoreClock.CalendarDay(store));
        store.WorldHours = 24;
        Assert.Equal(1, StoreClock.CalendarDay(store));
    }

    [Fact]
    public void WagesAccruedAndWagesPaidCanFallOnDifferentDates()
    {
        var store = new StoreState { Cash = 8m, WorldHours = 23.9 };
        var employee = new EmployeeData();
        Payroll.Advance(store, employee, .25);
        store.WorldHours = 24;
        store.Cash = 60;
        Payroll.PayArrears(store);
        var first = store.Finances.Sum(new(0, 0));
        var second = store.Finances.Sum(new(1, 1));
        Assert.Equal(60m, first.Wages);
        Assert.Equal(8m, first.WagesPaid);
        Assert.Equal(0m, second.Wages);
        Assert.Equal(52m, second.WagesPaid);
        Assert.Equal(0, store.WagesPayable);
    }

    [Fact]
    public void RestockCancellationShowsChargeAndRefundOnTheDatesTheyHappened()
    {
        var item = Fixtures.Item("tv43");
        item.Stock = 0;
        var store = Fixtures.Shop(item);
        var orders = new RestockOrders(store);
        Assert.True(orders.Enqueue(item) && orders.Collect());
        store.WorldHours = 24;
        orders.Cancel();
        orders.Cancel();
        Assert.Equal(270m, store.Finances.Sum(new(0, 0)).Restocking);
        Assert.Equal(270m, store.Finances.Sum(new(1, 1)).RestockRefunds);
        Assert.Equal(0m, store.Finances.Sum(new(0, 6)).CashFlow);
    }

    [Fact]
    public void UndoAndRedoKeepTheClockAndPreservePayrollAfterTheEdit()
    {
        var store = new StoreState { Cash = 400m };
        var history = new StoreHistory();
        history.Record(store);
        store.Cash -= 40m;
        store.Finances.ForDay(0).Build = 40m;
        store.WorldHours = 25;
        Payroll.Advance(store, new(), .25);
        var undone = history.Undo(store);
        Assert.Equal(25, undone.WorldHours);
        Assert.Equal(340m, undone.Cash);
        Assert.Equal(0m, undone.Finances.Sum(new(0, 0)).Build);
        Assert.Equal(60m, undone.Finances.Sum(new(1, 1)).WagesPaid);
        var redone = history.Redo(undone);
        Assert.Equal(300m, redone.Cash);
        Assert.Equal(40m, redone.Finances.Sum(new(0, 0)).Build);
        Assert.Equal(60m, redone.Finances.Sum(new(1, 1)).WagesPaid);
    }

    [Fact]
    public void MigrationPreservesLifetimeTotalsAndLeavesPriorDatesUnassigned()
    {
        var old = new StoreState { Schema = 4, Revenue = 2000m, CostOfSales = 1300m, WageExpense = 200m, WorldHours = 100 };
        var store = StoreState.Parse(old.Serialize());
        Assert.Equal(7, store.Schema);
        Assert.Equal(2000m, store.Revenue);
        Assert.Equal(1300m, store.CostOfSales);
        Assert.True(store.Finances.Imported);
        Assert.Equal(4, store.Finances.FirstDay);
        Assert.Empty(store.Finances.Days);
        store.Finances.ForDay(4).Build = 90m;
        var restored = StoreState.Parse(store.Serialize());
        Assert.Equal(90m, restored.Finances.Sum(new(0, 6)).Build);
    }

    [Fact]
    public void RentBillsCompletedDaysOnceAndRecordsExpenseAndPaymentOnTheirDates()
    {
        var store = new StoreState { WorldHours = 23.99, Cash = 430m };
        Assert.Equal(0, BuildingRent.BillCompletedDays(store));
        store.WorldHours = 24;
        Assert.Equal(1, BuildingRent.BillCompletedDays(store));
        Assert.Equal(300m, BuildingRent.PayArrears(store));
        Assert.Equal(0, BuildingRent.BillCompletedDays(store));
        Assert.Equal(130m, store.Cash);
        Assert.Equal(-300m, store.Finances.Sum(new(0, 0)).NetProfit);
        Assert.Equal(0m, store.Finances.Sum(new(0, 0)).CashFlow);
        Assert.Equal(-300m, store.Finances.Sum(new(1, 1)).CashFlow);
        store = StoreState.Parse(store.Serialize());
        Assert.Equal(0, BuildingRent.BillCompletedDays(store));
        Assert.Equal(0m, BuildingRent.PayArrears(store));
        store.WorldHours = 72;
        Assert.Equal(2, BuildingRent.BillCompletedDays(store));
        Assert.Equal(130m, BuildingRent.PayArrears(store));
        Assert.Equal(470m, store.RentPayable);
        Assert.Equal(0m, store.Cash);
        store.Cash = 500m;
        Assert.Equal(470m, BuildingRent.PayArrears(store));
        Assert.Equal(0m, store.RentPayable);
        Assert.Equal(900m, store.RentTotalPaid);
        Assert.Equal(30m, store.Cash);
    }

    [Fact]
    public void ExistingStoresStartPayingAtNextMidnightWithoutBackdatedBills()
    {
        var store = new StoreState { Schema = 5, WorldHours = 10 * 24 + 18 };
        store.Finances.ForDay(3).Revenue = 72;
        store = StoreState.Parse(store.Serialize());
        Assert.Equal(0, BuildingRent.BillCompletedDays(store));
        Assert.Equal(72m, store.Finances.Sum(new(0, 6)).Revenue);
        store.WorldHours = 11 * 24;
        Assert.Equal(1, BuildingRent.BillCompletedDays(store));
        Assert.Equal(300m, store.Finances.Sum(new(10, 10)).Rent);
        Assert.Equal(0m, store.Finances.Sum(new(0, 9)).Rent);
    }

    [Fact]
    public void LayoutUndoAndRedoDoNotRefundRentOrResetBilling()
    {
        var store = new StoreState { Cash = 500m };
        var history = new StoreHistory();
        history.Record(store);
        store.Cash -= 40m;
        store.Finances.ForDay(0).Build = 40m;
        store.WorldHours = 24;
        BuildingRent.BillCompletedDays(store);
        BuildingRent.PayArrears(store);
        var undone = history.Undo(store);
        Assert.Equal(200m, undone.Cash);
        Assert.Equal(300m, undone.Finances.Sum(new(0, 0)).Rent);
        Assert.Equal(300m, undone.Finances.Sum(new(1, 1)).RentPaid);
        Assert.Equal(0, BuildingRent.BillCompletedDays(undone));
        var redone = history.Redo(undone);
        Assert.Equal(160m, redone.Cash);
        Assert.Equal(300m, redone.RentTotalPaid);
        Assert.Equal(0, BuildingRent.BillCompletedDays(redone));
    }

    [Fact]
    public void FutureHistoryIsRejected()
    {
        var state = new StoreState();
        state.Finances.ForDay(1).Build = 20m;
        Assert.Throws<InvalidDataException>(() => StoreState.Parse(state.Serialize()));
    }
}
