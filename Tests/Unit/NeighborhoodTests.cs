// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using Xunit;

namespace BoomingStore.Tests;

public class NeighborhoodTests
{
    [Fact]
    public void OnlyTwoSharedModelsCanStartAtFivePercentBelowWithProfit()
    {
        var state = new StoreState { Market = new(), KeeperX = 0 };
        for (var hour = 0; hour < 32; hour += 4)
        {
            var openingModels = Catalog.Products.Where(p => NeighborhoodMarket.RivalPrice(p, hour) is { } offer &&
                NeighborhoodMarket.RoundMoney(offer * .95m) > NeighborhoodMarket.Quote(state, p)).Select(p => p.Id);
            Assert.Equal(new[] { "tv43", "sofa" }, openingModels);
        }
        Assert.Null(NeighborhoodMarket.RivalPrice(Catalog.Get("headphones"), 9));
        Assert.Equal(.65m * 449, NeighborhoodMarket.RivalCost(Catalog.Get("tv43")));
    }

    [Fact]
    public void MatchedPricesHaveContinuousPurchaseOdds()
    {
        Assert.Equal(.88, NeighborhoodMarket.PurchaseChance(95, 100, .3), 6);
        Assert.Equal(.78, NeighborhoodMarket.PurchaseChance(100, 100, .3), 6);
        Assert.Equal(.10, NeighborhoodMarket.PurchaseChance(110, 100, .3), 6);
        Assert.Equal(.05, NeighborhoodMarket.PurchaseChance(120, 100, .3), 6);
        Assert.InRange(NeighborhoodMarket.PurchaseChance(109.99m, 100, .3), .10, .101);
        Assert.InRange(NeighborhoodMarket.PurchaseChance(110.01m, 100, .3), .099, .10);
        Assert.Equal(.3, NeighborhoodMarket.PurchaseChance(149, null, .3), 6);
    }

    [Fact]
    public void ModelAndBrandSalesLowerFutureQuotesWithoutChangingPaidStockCost()
    {
        var item = Fixtures.Item("tv43");
        item.PaidCost = 404.10m;
        var state = Fixtures.Shop(item);
        state.KeeperX = 0;
        var market = state.Market = new();
        Assert.Equal(.90m, NeighborhoodMarket.SupplierRate(market, item.Product));
        market.OwnerSales[item.Kind] = 1;
        market.OwnerSales["tv55"] = 6;
        var trading = new StoreTrading(state);
        Assert.True(trading.TryReserve(1, item));
        Assert.Equal(404.10m, trading.Checkout(1)!.Cost);
        Assert.Equal(2, market.OwnerSales[item.Kind]);
        Assert.Equal(.85m, NeighborhoodMarket.SupplierRate(market, item.Product));
        Assert.Equal(.88m, NeighborhoodMarket.SupplierRate(market, Catalog.Get("tv32")));
        market.OwnerSales[item.Kind] = 100;
        Assert.Equal(.50m, NeighborhoodMarket.SupplierRate(market, item.Product));
        Assert.Equal(224.50m, NeighborhoodMarket.Quote(state, item.Product));
    }

    [Fact]
    public void ReturnKeepsItsOriginalBasisAfterADiscountedReplacement()
    {
        var item = Fixtures.Item("tv43");
        item.PaidCost = 404.10m;
        var state = Fixtures.Shop(item);
        state.KeeperX = 0;
        var market = state.Market = new();
        var trade = new StoreTrading(state);
        Assert.True(trade.TryReserve(1, item));
        market.OwnerSales[item.Kind] = 2;
        var orders = new RestockOrders(state);
        Assert.True(orders.Enqueue(item));
        Assert.True(orders.Collect());
        Assert.Same(item, orders.Deliver());
        Assert.Equal(390.63m, item.UnitCost);
        trade.Cancel(1, true);
        Assert.True(trade.TryReserve(2, item));
        Assert.Equal(390.63m, trade.Checkout(2)!.Cost);
        var settled = StoreState.Parse(trade.SettledSnapshot().Serialize());
        var returned = Assert.Single(settled.Items);
        Assert.True(returned.Used);
        Assert.Equal(404.10m, returned.UnitCost);
        Assert.Equal(returned.UnitCost, returned.Price);
        Assert.Equal(3, settled.Market!.OwnerSales[item.Kind]);
    }

    [Fact]
    public void EarningTheModelLeadLocksInSupplierDiscount()
    {
        var state = new StoreState { Market = new(), KeeperX = 0 };
        var tv = Catalog.Get("tv43");
        var market = state.Market;
        for (var i = 0; i < 6; i++) NeighborhoodMarket.RecordSale(market, tv);
        Assert.DoesNotContain(tv.Id, market.LeadingModels);
        var tiedQuote = NeighborhoodMarket.SupplierRate(market, tv);
        NeighborhoodMarket.RecordSale(market, tv);
        Assert.Contains(tv.Id, market.LeadingModels);
        Assert.Equal(tiedQuote - .03m, NeighborhoodMarket.SupplierRate(market, tv));
        market.RivalSales[tv.Id] = 5;
        var loaded = StoreState.Parse(state.Serialize());
        Assert.Equal(tiedQuote - .03m, NeighborhoodMarket.SupplierRate(loaded.Market!, tv));
    }

    [Fact]
    public void RivalCheckoutSettlesAtAgreedPricesAndSurvivesSave()
    {
        var state = new StoreState { Market = new(), WorldHours = 9, KeeperX = 0 };
        var market = state.Market;
        var tv = Catalog.Get("tv43");
        var speaker = Catalog.Get("speaker");
        Assert.Equal(NeighborhoodMarket.RivalPrice(tv, 9), NeighborhoodMarket.RivalPrice(tv, 11.99));
        Assert.NotEqual(NeighborhoodMarket.RivalPrice(tv, 11.99), NeighborhoodMarket.RivalPrice(tv, 12));
        Assert.True(NeighborhoodMarket.RivalOpen(15));
        Assert.False(NeighborhoodMarket.RivalOpen(1));
        NeighborhoodMarket.RecordRivalCheckout(market, RivalStore.Furniture, [(tv, 451m)]);
        Assert.Empty(market.RecordedTrade);
        NeighborhoodMarket.RecordRivalCheckout(market, RivalStore.Electronics, [(tv, 451m), (speaker, 83m)]);
        var loaded = StoreState.Parse(state.Serialize()).Market!;
        Assert.Equal(7, NeighborhoodMarket.RivalUnits(loaded, tv));
        Assert.Equal(0, NeighborhoodMarket.RivalUnits(loaded, Catalog.Get("headphones")));
        var total = loaded.RecordedTrade[RivalStore.Electronics];
        Assert.Equal(1, total.Transactions);
        Assert.Equal(534m, total.Revenue);
        Assert.Equal(NeighborhoodMarket.RivalCost(tv) + NeighborhoodMarket.RivalCost(speaker), total.Cost);
        state.Items.Add(new StoreItem { Kind = tv.Id, ForSale = true, Price = 410m });
        Assert.True(NeighborhoodMarket.RivalPurchaseChance(state, true, tv, 451m) < .11);
        Assert.Equal(.79, NeighborhoodMarket.RivalPurchaseChance(state, false, tv, 451m), 6);
    }

    [Fact]
    public void StarterTrafficAccumulatesMoreSlowlyAndCapsAtThree()
    {
        var legacy = new CustomerArrivals(() => .5f);
        var neighborhood = new CustomerArrivals(() => .5f);
        Assert.True(legacy.Tick(15, 0, true));
        Assert.False(neighborhood.Tick(12, 0, true, neighborhood: true));
        Assert.False(neighborhood.Tick(90, 3, true, neighborhood: true));
        Assert.True(neighborhood.Tick(15, 2, true, neighborhood: true));
    }
}
