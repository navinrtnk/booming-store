// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
namespace BoomingStore;

/// <summary>Bill each completed calendar day at midnight and retain any unpaid rent.</summary>
public static class BuildingRent
{
    public const decimal DailyRate = 300;

    public static int BillCompletedDays(StoreState store)
    {
        var today = StoreClock.CalendarDay(store);
        var billed = 0;
        while (store.RentBilledThroughDay + 1 < today)
        {
            var day = ++store.RentBilledThroughDay;
            store.RentPayable += DailyRate;
            store.Finances.ForDay(day).Rent += DailyRate;
            billed++;
        }
        return billed;
    }

    public static decimal PayArrears(StoreState store)
    {
        var paid = Math.Min(store.Cash, store.RentPayable);
        if (paid <= 0) return 0;
        store.Cash -= paid;
        store.RentPayable -= paid;
        store.RentTotalPaid += paid;
        store.RecordToday().RentPaid += paid;
        return paid;
    }
}
