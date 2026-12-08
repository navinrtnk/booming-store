// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using System.Text.Json.Serialization;

namespace BoomingStore;

public enum ReportPeriod { Day = 1, Week = 7, Month = 30 }

public readonly record struct ReportDates(int Start, int End)
{
    public static ReportDates For(int day, ReportPeriod period)
    {
        var count = (int)period;
        var start = day / count * count;
        return new(start, start + count - 1);
    }
}

/// <summary>Settled player activity by in-game calendar day, independent of store opening hours.</summary>
public sealed class StoreFinances
{
    public int FirstDay { get; set; }
    public bool Imported { get; set; }
    public Dictionary<int, FinanceTotals> Days { get; set; } = [];
    [JsonIgnore] public int Revision { get; private set; }

    public FinanceTotals ForDay(int day)
    {
        if (!Days.TryGetValue(day, out var totals)) Days.Add(day, totals = new());
        Revision++;
        return totals;
    }

    public FinanceTotals Sum(ReportDates dates)
    {
        var totals = new FinanceTotals();
        for (var day = dates.Start; day <= dates.End; day++)
            if (Days.TryGetValue(day, out var row)) totals.Add(row);
        return totals;
    }

    /// <summary>Restore costs from layout edits while keeping any payroll and trading since the edit.</summary>
    internal void RestoreLayout(StoreFinances snapshot)
    {
        foreach (var day in Days.Keys.Union(snapshot.Days.Keys).ToArray())
        {
            var row = ForDay(day);
            var edit = snapshot.Days.GetValueOrDefault(day);
            row.Merchandise = edit?.Merchandise ?? 0;
            row.Build = edit?.Build ?? 0;
            row.FixtureRecoveries = edit?.FixtureRecoveries ?? 0;
            row.StockRecoveries = edit?.StockRecoveries ?? 0;
            row.StockWriteOff = edit?.StockWriteOff ?? 0;
            if (row.Empty) Days.Remove(day);
        }
    }

    internal bool IsValid(int currentDay) => FirstDay >= 0 && FirstDay <= currentDay && Days != null &&
        Days.Count <= currentDay - FirstDay + 1 &&
        Days.All(day => day.Key >= FirstDay && day.Key <= currentDay && day.Value is { Valid: true });
}

public sealed class FinanceTotals
{
    public long Transactions { get; set; }
    public long Units { get; set; }
    public decimal Revenue { get; set; }
    public decimal CostOfSales { get; set; }
    public decimal Wages { get; set; }
    public decimal WagesPaid { get; set; }
    public decimal Rent { get; set; }
    public decimal RentPaid { get; set; }
    public decimal Training { get; set; }
    public decimal Recruitment { get; set; }
    public decimal Build { get; set; }
    public decimal Merchandise { get; set; }
    public decimal Restocking { get; set; }
    public decimal RestockRefunds { get; set; }
    public decimal FixtureRecoveries { get; set; }
    public decimal StockRecoveries { get; set; }
    public decimal StockWriteOff { get; set; }
    [JsonIgnore] public decimal GrossProfit => Revenue - CostOfSales;
    [JsonIgnore] public decimal NetProfit => GrossProfit - Wages - Rent - Training - Recruitment - Build + FixtureRecoveries - StockWriteOff;
    [JsonIgnore] public decimal CashFlow => Revenue - WagesPaid - RentPaid - Training - Recruitment - Restocking + RestockRefunds + LayoutCashFlow;
    [JsonIgnore] internal decimal LayoutCashFlow => FixtureRecoveries + StockRecoveries - Build - Merchandise;
    [JsonIgnore] internal bool Empty => Transactions == 0 && Units == 0 && Revenue == 0 && CostOfSales == 0 && Wages == 0 &&
        WagesPaid == 0 && Rent == 0 && RentPaid == 0 && Training == 0 && Recruitment == 0 && Build == 0 && Merchandise == 0 && Restocking == 0 && RestockRefunds == 0 &&
        FixtureRecoveries == 0 && StockRecoveries == 0 && StockWriteOff == 0;
    [JsonIgnore] internal bool Valid => Transactions >= 0 && Units >= Transactions && Units <= int.MaxValue &&
        ValidMoney(Revenue) && ValidMoney(CostOfSales) && ValidMoney(Wages) && ValidMoney(WagesPaid) &&
        ValidMoney(Rent) && ValidMoney(RentPaid) && ValidMoney(Training) && ValidMoney(Recruitment) && ValidMoney(Build) && ValidMoney(Merchandise) && ValidMoney(Restocking) &&
        ValidMoney(RestockRefunds) && ValidMoney(FixtureRecoveries) && ValidMoney(StockRecoveries) && ValidMoney(StockWriteOff);
    private static bool ValidMoney(decimal amount) => amount is >= 0 and <= 1_000_000_000_000m;

    internal void Add(FinanceTotals row)
    {
        Transactions += row.Transactions;
        Units += row.Units;
        Revenue += row.Revenue;
        CostOfSales += row.CostOfSales;
        Wages += row.Wages;
        WagesPaid += row.WagesPaid;
        Rent += row.Rent;
        RentPaid += row.RentPaid;
        Training += row.Training;
        Recruitment += row.Recruitment;
        Build += row.Build;
        Merchandise += row.Merchandise;
        Restocking += row.Restocking;
        RestockRefunds += row.RestockRefunds;
        FixtureRecoveries += row.FixtureRecoveries;
        StockRecoveries += row.StockRecoveries;
        StockWriteOff += row.StockWriteOff;
    }
}
