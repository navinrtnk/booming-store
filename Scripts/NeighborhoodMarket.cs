// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using System.Text.Json.Serialization;

namespace BoomingStore;

public enum RivalStore { Electronics, Furniture }

public sealed class MarketProgress
{
    public Dictionary<string, int> OwnerSales { get; set; } = [];
    public Dictionary<string, int> RivalSales { get; set; } = [];
    public HashSet<string> LeadingModels { get; set; } = [];
    public Dictionary<RivalStore, RivalTrade> RecordedTrade { get; set; } = [];
    public Dictionary<string, RivalListing> Listings { get; set; } = [];
    public List<MarketNews> News { get; set; } = [];
    [JsonIgnore] public int RivalRevision { get; set; }
    [JsonIgnore] internal long LastSample { get; set; } = -1;
}

public sealed class RivalTrade
{
    public decimal Revenue { get; set; }
    public decimal Cost { get; set; }
    public int Transactions { get; set; }
    public StoreFinances Finances { get; set; } = new();
    public Dictionary<string, RivalModelTrade> Models { get; set; } = [];
    public decimal Wages { get; set; }
    public decimal Rent { get; set; }
    public decimal Training { get; set; }
    public decimal Recruitment { get; set; }
    public int SalesLevel { get; set; } = 1;
    public int LastTrainingDay { get; set; } = -7;
    [JsonIgnore] public decimal NetProfit => Revenue - Cost - Wages - Rent - Training - Recruitment;
    [JsonIgnore] public decimal Cash => NeighborhoodMarket.RivalOpeningReserve + NetProfit;
}

public readonly record struct UnitMarketInfo(decimal? Price, bool InStock, bool Used, decimal? GrossProfit,
    decimal NextCost, int UnitsSold, RivalStore? Seller, decimal? RivalPrice, int RivalUnits, double? PurchaseChance, double? RivalChance);

public static partial class NeighborhoodMarket
{
    public const decimal RivalCostRate = .65m;
    public static string Name(RivalStore rival) => rival == RivalStore.Electronics ? "Volt & Vision" : "Form House";
    public static RivalStore? Seller(Product product) => product.Id switch
    {
        "headphones" or "laptop_pro" or "bowl" => null,
        _ when product.Electronics => RivalStore.Electronics,
        _ when product.Merchandise => RivalStore.Furniture,
        _ => null
    };
    public static decimal RoundMoney(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);
    public static decimal RivalCost(MarketProgress market, Product product) => RoundMoney(product.Price * RivalSupplierRate(market, product));
    public static decimal? RivalPrice(MarketProgress market, Product product)
    {
        if (Seller(product) == null) return null;
        var listing = market.Listings.GetValueOrDefault(product.Id);
        return listing is { Delisted: true } ? null : listing is { Price: > 0 } ? listing.Price : OpeningPrice(product);
    }
    private static decimal OpeningPrice(Product product) => RoundMoney(product.Price * (product.Id is "tv43" or "sofa" ? 1.10m : .915m));

    public static decimal? RivalPrice(StoreState state, Product product) => state.Market is { } market ? RivalPrice(market, product) : null;
    public static decimal BrandRate(MarketProgress progress, string brand)
    {
        var units = progress.OwnerSales.Where(entry => Catalog.Get(entry.Key).Brand == brand).Sum(entry => (long)entry.Value);
        return VolumeBrandDiscount(units);
    }
    private static decimal VolumeBrandDiscount(long units) => units switch { >= 100 => .10m, >= 45 => .07m, >= 20 => .04m, >= 8 => .02m, _ => 0m };
    public static decimal SupplierRate(MarketProgress progress, Product product)
    {
        var units = progress.OwnerSales.GetValueOrDefault(product.Id);
        var modelDiscount = units switch { >= 60 => .30m, >= 30 => .22m, >= 15 => .14m, >= 5 => .07m, >= 2 => .03m, _ => 0m };
        var leadershipDiscount = progress.LeadingModels.Contains(product.Id) ? .03m : 0;
        return Math.Max(.50m, .90m - modelDiscount - leadershipDiscount - BrandRate(progress, product.Brand));
    }
    public static decimal Quote(StoreState state, Product product) =>
        state.Market != null && product.Merchandise ? RoundMoney(product.Price * SupplierRate(state.Market, product)) : product.Cost;

    public static double PurchaseChance(decimal price, decimal? rivalPrice, double ordinaryChance)
    {
        ordinaryChance = Math.Clamp(ordinaryChance, 0, 1);
        if (rivalPrice is not { } rival || rival <= 0) return ordinaryChance;
        var markup = (double)(price / rival - 1);
        if (markup <= 0) return Math.Clamp(.78 + -markup * 2, .78, .99);
        if (markup <= .10) return .78 - markup * 6.8;
        return .10 * Math.Pow(.5, (markup - .10) / .10);
    }

    internal static double ShelfPurchaseChance(Product product, decimal price, decimal? rivalPrice)
    {
        var ratio = (float)(price / product.Price);
        var ordinary = Math.Clamp(.94f - Math.Max(0, ratio - .8f) * .7f, .04f, .98f);
        return PurchaseChance(price, rivalPrice, ordinary);
    }

    public static UnitMarketInfo InspectUnit(StoreState state, Product product, StoreItem? display = null)
    {
        var market = state.Market ?? throw new InvalidOperationException("Unit comparisons require a neighborhood market.");
        if (display != null && (!display.ForSale || display.Kind != product.Id || !state.Items.Contains(display))) display = null;
        display ??= state.Items.Where(item => item.ForSale && item.Kind == product.Id)
            .OrderByDescending(item => item.Stock > 0).ThenBy(item => item.Price).FirstOrDefault();
        var stocked = display is { Stock: > 0 } ? display : null;
        var rivalPrice = RivalPrice(market, product);
        var ownerChance = stocked == null ? (double?)null : ShelfPurchaseChance(product, stocked.Price, rivalPrice);
        var rivalChance = rivalPrice is { } offer ? RivalChance(state, product, offer, PlayerShelfPrice(state, product)) : (double?)null;
        return new(display?.Price, stocked != null, display?.Used == true, stocked == null ? null : stocked.Price - stocked.UnitCost,
            Quote(state, product), market.OwnerSales.GetValueOrDefault(product.Id), Seller(product), rivalPrice,
            RivalUnits(market, product), ownerChance, rivalChance);
    }

    public static void RecordSale(MarketProgress market, Product product)
    {
        var units = market.OwnerSales.GetValueOrDefault(product.Id) + 1;
        market.OwnerSales[product.Id] = units;
        if (Seller(product) != null && units > RivalUnits(market, product))
            market.LeadingModels.Add(product.Id);
    }

    public static int RivalUnits(MarketProgress market, Product product) =>
        Seller(product) == null ? 0 : OpeningUnits(product) + market.RivalSales.GetValueOrDefault(product.Id);
    private static int OpeningUnits(Product product) => product.Id is "tv43" or "sofa" ? 6 : 12;

    public static bool RivalOpen(double worldHours) => worldHours % 24 is >= OpeningHour and < ClosingHour;

    public static double RivalPurchaseChance(StoreState state, bool playerOpen, Product product, decimal price) =>
        RivalChance(state, product, price, playerOpen ? PlayerShelfPrice(state, product) : null);

    private static double RivalChance(StoreState state, Product product, decimal price, decimal? cheapest)
    {
        var chance = RivalPurchaseChance(price, cheapest);
        var level = Seller(product) is { } rival ? state.Market?.RecordedTrade.GetValueOrDefault(rival)?.SalesLevel ?? 1 : 1;
        var assisted = SalesTraining.AssistedChance(chance, price, cheapest, level, .8, CustomerMood.Happy);
        if (cheapest == null || price <= cheapest) assisted += (1 - assisted) * .035 * (level - 1);
        return chance + .65 * (assisted - chance);
    }

    internal static decimal? PlayerShelfPrice(StoreState state, Product product) => state.Items
        .Where(i => i.ForSale && !i.Used && i.Stock > 0 && i.Kind == product.Id).Select(i => (decimal?)i.Price).Min();

    private static double RivalPurchaseChance(decimal price, decimal? cheapest)
    {
        // A small core of loyal customers stays with the rival even at a large premium.
        return cheapest != null && cheapest < price ? Math.Max(.07, PurchaseChance(price, cheapest, .79)) : .79;
    }

    public static void RecordRivalCheckout(StoreState state, RivalStore rival, IReadOnlyList<(Product Product, decimal Price)> basket)
    {
        if (state.Market is not { } market || basket.Count == 0 || basket.Any(line => Seller(line.Product) != rival || line.Price is <= 0 or > 99999)) return;
        SettleRivalCheckout(market, Trade(market, rival), StoreClock.CalendarDay(state), basket);
    }

    private static void SettleRivalCheckout(MarketProgress market, RivalTrade totals, int day, IReadOnlyList<(Product Product, decimal Price)> basket)
    {
        var daily = totals.Finances.ForDay(day);
        foreach (var (product, price, cost) in basket.Select(line => (line.Product, line.Price, RivalCost(market, line.Product))).ToArray())
        {
            market.RivalSales[product.Id] = market.RivalSales.GetValueOrDefault(product.Id) + 1;
            Signal(market, product, day).RivalUnits++;
            if (!totals.Models.TryGetValue(product.Id, out var model)) totals.Models[product.Id] = model = new();
            model.Record(day, price, cost, product.Price);
            totals.Revenue += price;
            totals.Cost += cost;
            daily.Units++;
            daily.Revenue += price;
            daily.CostOfSales += cost;
            daily.Restocking += cost;
        }
        totals.Transactions++;
        daily.Transactions++;
        market.RivalRevision++;
    }
}
