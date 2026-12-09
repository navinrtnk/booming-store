// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using System.Text.Json;
namespace BoomingStore;
public sealed record PurchaseReceipt(StoreItem Item, decimal Price, decimal Cost);
public sealed class ReturnedUnit
{
    public int ItemId { get; set; }
    public bool Used { get; set; }
    public decimal? PaidCost { get; set; }
}
public sealed record CheckoutReceipt(IReadOnlyList<PurchaseReceipt> Lines)
{
    public decimal Cost => Lines.Sum(line => line.Cost);
    public decimal Price => Lines.Sum(line => line.Price);
}
/// <summary>Carts own units independently of displays. A checkout settles its whole basket once.</summary>
public sealed class StoreTrading(StoreState state)
{
    private sealed record Unit(PurchaseReceipt Receipt, bool Used);
    private readonly Dictionary<ulong, List<Unit>> _carts = [];
    private readonly HashSet<ulong> _discountedCarts = [];
    public int Reserved(StoreItem item) => _carts.Values.Sum(cart => cart.Count(u => u.Receipt.Item.Id == item.Id));
    public int CartCount(ulong buyer) => _carts.TryGetValue(buyer, out var cart) ? cart.Count : 0;
    public decimal CartValue(ulong buyer) => _carts.TryGetValue(buyer, out var cart) ? cart.Sum(u => u.Receipt.Price) : 0;
    public bool TryReserve(ulong buyer, StoreItem item, decimal? agreedPrice = null)
    {
        if (!state.Items.Contains(item) || !item.ForSale || item.Stock < 1 || item.Price is < 1 or > 99999) return false;
        if (!_carts.TryGetValue(buyer, out var cart)) _carts[buyer] = cart = [];
        if (cart.Count >= 3 || cart.Any(u => u.Receipt.Item.Id == item.Id)) return false;
        var price = item.Used ? item.UnitCost : Math.Clamp(agreedPrice ?? item.Price, 1, item.Price);
        cart.Add(new(new(item, price, item.UnitCost), item.Used)); item.Stock = 0; return true;
    }
    public bool TryApplyCourtesyOffer(ulong buyer)
    {
        if (_discountedCarts.Contains(buyer) || !_carts.TryGetValue(buyer, out var cart)) return false;
        var index = cart.FindIndex(unit => !unit.Used && CourtesyPrice(unit.Receipt.Price, unit.Receipt.Cost) < unit.Receipt.Price);
        if (index < 0) return false;
        var unit = cart[index];
        cart[index] = unit with { Receipt = unit.Receipt with { Price = CourtesyPrice(unit.Receipt.Price, unit.Receipt.Cost) } };
        _discountedCarts.Add(buyer);
        return true;
    }
    public static decimal CourtesyPrice(decimal shelfPrice, decimal unitCost) =>
        Math.Min(shelfPrice, Math.Max(unitCost, NeighborhoodMarket.RoundMoney(shelfPrice * .95m)));

    public void Cancel(ulong buyer, bool used = false)
    {
        _discountedCarts.Remove(buyer);
        if (!_carts.Remove(buyer, out var cart)) return;
        foreach (var unit in cart)
            if (state.Items.Contains(unit.Receipt.Item)) state.Returns.Add(new() { ItemId = unit.Receipt.Item.Id, Used = used || unit.Used, PaidCost = unit.Receipt.Cost });
    }
    public IEnumerable<StoreItem> ProcessReturns(Func<StoreItem, bool>? canPlace = null)
    {
        foreach (var unit in state.Returns.ToArray())
        {
            var item = state.Items.FirstOrDefault(i => i.Id == unit.ItemId);
            if (item == null) { state.Returns.Remove(unit); continue; }
            if (canPlace != null && !canPlace(item) || item.Stock != 0 || state.RestockQueue.Contains(item.Id) || state.Employees.Any(e => e.Target == item.Id)) continue;
            item.RestockNew();
            item.PaidCost = unit.PaidCost;
            if (unit.Used) { item.NewPrice = item.Price; item.Used = true; item.Price = item.UnitCost; }
            state.Returns.Remove(unit); yield return item;
        }
    }
    public StoreState SettledSnapshot()
    {
        var snapshot = JsonSerializer.Deserialize<StoreState>(state.Serialize())!;
        snapshot.Live = null;
        if (snapshot.NextKeeperCommand?.TargetsShopper == true) snapshot.NextKeeperCommand = null;
        foreach (var cart in _carts.Values) foreach (var unit in cart)
            snapshot.Returns.Add(new() { ItemId = unit.Receipt.Item.Id, Used = unit.Used, PaidCost = unit.Receipt.Cost });
        var trading = new StoreTrading(snapshot); _ = trading.ProcessReturns().ToArray();
        return StoreState.Parse(snapshot.Serialize());
    }
    internal CartSave CaptureCart(ulong buyer) => new(
        _carts.TryGetValue(buyer, out var cart) ?
            cart.Select(unit => new CartLineSave(unit.Receipt.Item.Id, unit.Receipt.Price, unit.Receipt.Cost, unit.Used)).ToArray() : [],
        _discountedCarts.Contains(buyer));

    internal void RestoreCart(ulong buyer, CartSave saved, IReadOnlyDictionary<int, StoreItem> items)
    {
        if (saved.Lines.Length == 0) return;
        _carts.Add(buyer, saved.Lines.Select(line => new Unit(new(items[line.ItemId], line.Price, line.Cost), line.Used)).ToList());
        if (saved.Discounted) _discountedCarts.Add(buyer);
    }
    public CheckoutReceipt? Checkout(ulong buyer)
    {
        if (!_carts.TryGetValue(buyer, out var cart)) return null;
        if (cart.Any(u => !state.Items.Contains(u.Receipt.Item) || !u.Receipt.Item.ForSale)) { Cancel(buyer); return null; }
        _carts.Remove(buyer);
        _discountedCarts.Remove(buyer);
        var receipt = new CheckoutReceipt(cart.Select(u => u.Receipt).ToArray());
        var cost = receipt.Cost;
        if (state.Market != null)
            foreach (var line in receipt.Lines)
                NeighborhoodMarket.RecordPlayerCheckout(state, line.Item.Product);
        state.Cash += receipt.Price; state.Revenue += receipt.Price; state.DayRevenue += receipt.Price;
        state.CostOfSales += cost; state.DayCost += cost; state.Sales += cart.Count; state.DaySales += cart.Count; state.Transactions++;
        var today = state.RecordToday();
        today.Transactions++;
        today.Units += cart.Count;
        today.Revenue += receipt.Price;
        today.CostOfSales += cost;
        return receipt;
    }
}
