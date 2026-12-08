// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
namespace BoomingStore;

/// <summary>One purchased replacement in transit, paid at collection and delivered exactly once.</summary>
public sealed class RestockOrders(StoreState state)
{
    public StoreItem? Target => state.RestockQueue.Count == 0 ? null : state.Items.FirstOrDefault(i => i.Id == state.RestockQueue[0]);
    public bool Carrying => state.CarriedItemId != 0;
    public bool Busy => state.RestockQueue.Count > 0;
    public bool Enqueue(StoreItem item)
    {
        if (!state.Items.Contains(item) || !item.ForSale || item.Stock != 0 || state.RestockQueue.Contains(item.Id) || state.Employees.Any(e => e.Target == item.Id)) return false;
        state.RestockQueue.Add(item.Id); return true;
    }
    public bool Collect()
    {
        var item = Target;
        if (item == null || item.Stock != 0 || Carrying) return false;
        var quote = NeighborhoodMarket.Quote(state, item.Product);
        if (state.Cash < quote) return false;
        Charge(state, item, quote);
        state.CarriedItemId = item.Id;
        return true;
    }
    public StoreItem? Deliver()
    {
        var item = Target;
        if (item == null || item.Id != state.CarriedItemId || item.Stock != 0) return null;
        item.RestockNew(); state.CarriedItemId = 0; state.RestockQueue.RemoveAt(0); return item;
    }
    public void Cancel()
    {
        if (Carrying && state.Items.FirstOrDefault(i => i.Id == state.CarriedItemId) is { } item) Refund(state, item);
        state.CarriedItemId = 0; state.RestockQueue.Clear();
    }
    internal static void Charge(StoreState state, StoreItem item, decimal quote)
    {
        item.PaidCost = quote;
        state.Cash -= quote;
        state.RecordToday().Restocking += quote;
    }

    internal static void Refund(StoreState state, StoreItem item)
    {
        state.Cash += item.UnitCost;
        state.RecordToday().RestockRefunds += item.UnitCost;
    }
}
