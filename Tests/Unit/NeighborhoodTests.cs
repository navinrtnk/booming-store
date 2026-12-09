// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using Xunit;

namespace BoomingStore.Tests;

public class NeighborhoodTests
{
    [Fact]
    public void UnitInfoUsesPaidCostAndCountsSettledSalesByModel()
    {
        var product = Catalog.Get("tv43");
        var state = new StoreState { Market = new() };
        var item = new StoreItem { Kind = product.Id, ForSale = true, Price = 420, PaidCost = 350 };
        state.Items.Add(item);
        var checkout = new StoreTrading(state);
        Assert.True(checkout.TryReserve(7, item, 405));
        Assert.Equal(0, NeighborhoodMarket.InspectUnit(state, product).UnitsSold);
        Assert.Null(NeighborhoodMarket.InspectUnit(state, product).GrossProfit);
        Assert.NotNull(checkout.Checkout(7));
        item.RestockNew();

        var info = NeighborhoodMarket.InspectUnit(state, product, item);
        Assert.Equal(70m, info.GrossProfit);
        Assert.Equal(1, info.UnitsSold);
        Assert.Equal(6, info.RivalUnits);
        Assert.Equal(NeighborhoodMarket.Quote(state, product), info.NextCost);
        Assert.True(info.PurchaseChance > info.RivalChance);
        item.Used = true;
        item.Price = item.UnitCost;
        Assert.Equal(0m, NeighborhoodMarket.InspectUnit(state, product, item).GrossProfit);
    }

    [Fact]
    public void CatalogInfoUsesTheCheapestInStockDisplayAndRespectsDelisting()
    {
        var product = Catalog.Get("tv43");
        var state = new StoreState { Market = new() };
        var empty = new StoreItem { Kind = product.Id, ForSale = true, Price = 200, Stock = 0 };
        var stocked = new StoreItem { Kind = product.Id, ForSale = true, Price = 570, PaidCost = 590 };
        state.Items.AddRange([empty, stocked]);

        var info = NeighborhoodMarket.InspectUnit(state, product);
        Assert.Equal(570m, info.Price);
        Assert.Equal(-20m, info.GrossProfit);
        Assert.True(info.PurchaseChance < info.RivalChance);
        Assert.Null(NeighborhoodMarket.InspectUnit(state, product, empty).PurchaseChance);

        state.Market.Listings[product.Id] = new() { Delisted = true };
        info = NeighborhoodMarket.InspectUnit(state, product);
        Assert.Null(info.RivalPrice);
        Assert.Null(info.RivalChance);
        Assert.Equal(6, info.RivalUnits);
        Assert.NotNull(info.PurchaseChance);
    }

    [Fact]
    public void SelectedDisplayUsesItsOwnPriceAndCost()
    {
        var product = Catalog.Get("tv43");
        var state = new StoreState { Market = new() };
        var lower = new StoreItem { Kind = product.Id, ForSale = true, Price = 410, PaidCost = 350 };
        var selected = new StoreItem { Kind = product.Id, ForSale = true, Price = 490, PaidCost = 430 };
        state.Items.AddRange([lower, selected]);

        Assert.Equal(410m, NeighborhoodMarket.InspectUnit(state, product).Price);
        var specific = NeighborhoodMarket.InspectUnit(state, product, selected);
        Assert.Equal(490m, specific.Price);
        Assert.Equal(60m, specific.GrossProfit);

        state.Items.Remove(selected);
        Assert.Equal(410m, NeighborhoodMarket.InspectUnit(state, product, selected).Price);
    }

    [Fact]
    public void OnlyTwoSharedModelsCanStartAtFivePercentBelowWithProfit()
    {
        var state = new StoreState { Market = new(), KeeperX = 0 };
        var openingModels = Catalog.Products.Where(p => NeighborhoodMarket.RivalPrice(state.Market, p) is { } offer &&
            NeighborhoodMarket.RoundMoney(offer * .95m) > NeighborhoodMarket.Quote(state, p)).Select(p => p.Id);
        Assert.Equal(new[] { "tv43", "sofa" }, openingModels);
        Assert.Null(NeighborhoodMarket.RivalPrice(state.Market, Catalog.Get("headphones")));
        Assert.Equal(.65m * 449, NeighborhoodMarket.RivalCost(state.Market, Catalog.Get("tv43")));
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
        var opening = NeighborhoodMarket.RivalPrice(market, tv);
        state.WorldHours = 12;
        Assert.Equal(opening, NeighborhoodMarket.RivalPrice(market, tv));
        Assert.True(NeighborhoodMarket.RivalOpen(15));
        Assert.False(NeighborhoodMarket.RivalOpen(1));
        NeighborhoodMarket.RecordRivalCheckout(state, RivalStore.Furniture, [(tv, 451m)]);
        Assert.Empty(market.RecordedTrade);
        NeighborhoodMarket.RecordRivalCheckout(state, RivalStore.Electronics, [(tv, 451m), (speaker, 83m)]);
        var loaded = StoreState.Parse(state.Serialize()).Market!;
        Assert.Equal(7, NeighborhoodMarket.RivalUnits(loaded, tv));
        Assert.Equal(0, NeighborhoodMarket.RivalUnits(loaded, Catalog.Get("headphones")));
        var total = loaded.RecordedTrade[RivalStore.Electronics];
        Assert.Equal(1, total.Transactions);
        Assert.Equal(534m, total.Revenue);
        Assert.Equal(NeighborhoodMarket.RivalCost(market, tv) + NeighborhoodMarket.RivalCost(market, speaker), total.Cost);
        Assert.Equal(new[] { 451m, NeighborhoodMarket.RivalCost(market, tv), tv.Price }, new[] { total.Models[tv.Id].Revenue, total.Models[tv.Id].Wholesale, total.Models[tv.Id].Retail });
        var soldLot = Assert.Single(total.Models[tv.Id].Days[0]);
        Assert.Equal(451m, soldLot.Price);
        Assert.Equal(NeighborhoodMarket.RivalCost(market, tv), soldLot.Wholesale);
        Assert.Equal(2, total.Finances.Days[0].Units);
        state.Items.Add(new StoreItem { Kind = tv.Id, ForSale = true, Price = 410m });
        Assert.True(NeighborhoodMarket.RivalPurchaseChance(state, true, tv, 451m) < .11);
        Assert.Equal(.79, NeighborhoodMarket.RivalPurchaseChance(state, false, tv, 451m), 6);
    }

    [Fact]
    public void RivalAdjustsByOneStepPerDayAndCanUndercutAProfitableCompetitor()
    {
        var tv = Catalog.Get("tv43");
        var state = CompetitionStore(tv, 425m);
        var market = state.Market!;
        market.RecordedTrade[RivalStore.Electronics] = new() { Revenue = 200_000, Cost = 110_000 };
        var initial = NeighborhoodMarket.RivalPrice(market, tv)!.Value;
        for (var day = 0; day < 7; day++)
        {
            var before = NeighborhoodMarket.RivalPrice(market, tv)!.Value;
            ObserveSalesDay(state, day, tv);
            var after = NeighborhoodMarket.RivalPrice(market, tv)!.Value;
            Assert.InRange(before - after, 0m, tv.Price * .028m + .01m);
            Assert.True(after > NeighborhoodMarket.RivalCost(market, tv));
        }
        Assert.True(NeighborhoodMarket.RivalPrice(market, tv) < 425m);
        Assert.Equal(initial, NeighborhoodMarket.RivalPrice(new MarketProgress(), tv));
        Assert.Equal(NeighborhoodMarket.RivalPrice(new MarketProgress(), Catalog.Get("sofa")), NeighborhoodMarket.RivalPrice(market, Catalog.Get("sofa")));
        var trade = market.RecordedTrade[RivalStore.Electronics];
        Assert.Equal(SalesTraining.MaxLevel - 2, trade.SalesLevel);
        Assert.Equal(2 * SalesTraining.LevelCost, trade.Training);
        Assert.True(NeighborhoodMarket.RivalPurchaseChance(state, true, tv, 441m) > NeighborhoodMarket.PurchaseChance(441m, 425m, .79));
        Assert.True(NeighborhoodMarket.RivalPurchaseChance(state, false, tv, 441m) > .79);
        Assert.Contains(market.News, news => news.Kind == MarketNewsKind.PriceCut);
        for (var day = 7; day < 9; day++)
        {
            state.WorldHours = (day + 1) * 24d;
            NeighborhoodMarket.AdvanceRivals(state, day * 24d + 21);
        }
        Assert.Contains(market.News, news => news.Kind == MarketNewsKind.PriceRise);
        var saved = StoreState.Parse(state.Serialize()).Market!;
        Assert.Equal(market.News, saved.News);
        Assert.Equal(trade.Cash, saved.RecordedTrade[RivalStore.Electronics].Cash);
    }

    [Fact]
    public void RivalsLoseModelAndBrandTermsAndDropPersistentlyUnprofitableListings()
    {
        var tvs = new[] { Catalog.Get("tv32"), Catalog.Get("tv43"), Catalog.Get("tv55") };
        var state = CompetitionStore(tvs[0], 135m);
        var market = state.Market!;
        market.RivalSales[tvs[0].Id] = 5;
        var earned = NeighborhoodMarket.RivalSupplierRate(market, tvs[0]);
        Assert.True(earned < NeighborhoodMarket.RivalCostRate);
        foreach (var tv in tvs) market.OwnerSales[tv.Id] = 110;
        Assert.True(NeighborhoodMarket.RivalSupplierRate(market, tvs[0]) > earned);
        state.Items = tvs.Select((tv, i) => new StoreItem { Kind = tv.Id, Id = i + 1, Price = tv.Price * .53m, ForSale = true }).ToList();
        for (var day = 0; day < 6; day++) ObserveSalesDay(state, day, tvs);
        Assert.All(tvs, tv => Assert.NotNull(NeighborhoodMarket.RivalPrice(market, tv)));
        ObserveSalesDay(state, 6, tvs);
        Assert.All(tvs, tv => Assert.Null(NeighborhoodMarket.RivalPrice(market, tv)));
        Assert.Contains(market.News, news => news.Kind == MarketNewsKind.BrandDropped && news.Headline.Contains("Aster"));
        Assert.NotNull(NeighborhoodMarket.RivalPrice(market, Catalog.Get("tv65")));
        Assert.Equal(.90m - .30m - .10m, NeighborhoodMarket.SupplierRate(market, tvs[0]));
    }

    [Fact]
    public void TimeSkipAccruesIndependentRivalWagesRentAndSalesOnlyDuringTheirHours()
    {
        var state = new StoreState { Market = new(), WorldHours = 31 };
        var market = state.Market;
        NeighborhoodMarket.AdvanceRivals(state, 9, simulateSkippedHours: true);
        Assert.Equal(2, market.RecordedTrade.Count);
        foreach (var (rival, trade) in market.RecordedTrade)
        {
            var sheet = trade.Finances.Days[0];
            Assert.Equal(12 * 2 * Payroll.HourlyRate, trade.Wages);
            Assert.Equal(rival == RivalStore.Electronics ? 750 : 600, trade.Rent);
            Assert.Equal(trade.Revenue - trade.Cost - trade.Wages - trade.Rent, trade.NetProfit);
            Assert.Equal(trade.Revenue, trade.Models.Values.Sum(model => model.Revenue));
            Assert.Equal(trade.Cost, trade.Models.Values.Sum(model => model.Wholesale));
            Assert.Equal(sheet.CostOfSales, sheet.Restocking);
            Assert.NotEmpty(trade.Models);
            Assert.All(trade.Models.Keys, id => Assert.Equal(rival, NeighborhoodMarket.Seller(Catalog.Get(id))));
        }
        var sales = market.RivalSales.Values.Sum();
        state.WorldHours = 32;
        NeighborhoodMarket.AdvanceRivals(state, 31, simulateSkippedHours: true);
        Assert.Equal(sales, market.RivalSales.Values.Sum());
        Assert.Empty(market.News);
    }

    [Theory]
    [InlineData(8.75, 9.0, 0, true)]
    [InlineData(9.0, 9.25, 120, true)]
    [InlineData(20.75, 21.0, 120, false)]
    [InlineData(21.0, 21.25, 0, false)]
    public void PayrollAndShowroomUseTheSameOperatingHours(double previousHour, double hour, int wages, bool showroomOpen)
    {
        var state = new StoreState { Market = new(), WorldHours = hour };
        NeighborhoodMarket.AdvanceRivals(state, previousHour);
        Assert.Equal(showroomOpen, NeighborhoodMarket.RivalOpen(hour));
        Assert.All(state.Market.RecordedTrade.Values, ledger => Assert.Equal(wages, ledger.Wages));
    }

    [Theory]
    [InlineData(0, 1, 0)]
    [InlineData(20_000, 2, 0)]
    [InlineData(50_000, 3, 3000)]
    public void RivalRecruitmentDependsOnCashAndRecordsItsCost(int cash, int skill, int recruitment)
    {
        var tv = Catalog.Get("tv43");
        var state = CompetitionStore(tv, 430m);
        var market = state.Market!;
        market.RecordedTrade[RivalStore.Electronics] = new() { Cost = 30_000, Revenue = cash };
        for (var i = 0; i < 8; i++) NeighborhoodMarket.RecordPriceChoice(state, tv, wonByPlayer: true);
        state.WorldHours = 24;
        NeighborhoodMarket.AdvanceRivals(state, 21);
        var savedRival = StoreState.Parse(state.Serialize()).Market!.RecordedTrade[RivalStore.Electronics];
        Assert.Equal(skill, savedRival.SalesLevel);
        Assert.Equal(recruitment, savedRival.Recruitment);
        if (recruitment > 0)
        {
            Assert.Equal(recruitment, savedRival.Finances.Days[1].Recruitment);
            Assert.Contains(market.News, news => news.Kind == MarketNewsKind.StaffHired);
        }
    }

    private static StoreState CompetitionStore(Product product, decimal price) => new()
    {
        Market = new(), KeeperX = 0,
        Items = [new() { Kind = product.Id, Id = 1, Price = price, ForSale = true }]
    };

    private static void ObserveSalesDay(StoreState state, int day, params Product[] products)
    {
        state.WorldHours = day * 24d + 12;
        NeighborhoodMarket.ObserveCompetition(state);
        state.WorldHours += .25;
        NeighborhoodMarket.ObserveCompetition(state);
        foreach (var product in products)
        {
            for (var i = 0; i < 3; i++)
            {
                NeighborhoodMarket.RecordPlayerCheckout(state, product);
                NeighborhoodMarket.RecordPriceChoice(state, product, wonByPlayer: true);
            }
        }
        state.WorldHours = (day + 1) * 24d;
        NeighborhoodMarket.AdvanceRivals(state, day * 24d + 21);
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
