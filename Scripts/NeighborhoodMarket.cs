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
    [JsonIgnore] public int RivalRevision { get; set; }
}

public sealed class RivalTrade
{
    public decimal Revenue { get; set; }
    public decimal Cost { get; set; }
    public int Transactions { get; set; }
}

public static class NeighborhoodMarket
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
    public static decimal RivalCost(Product product) => RoundMoney(product.Price * RivalCostRate);
    public static decimal? RivalPrice(Product product, double worldHours)
    {
        if (Seller(product) == null) return null;
        var phase = (int)(worldHours / 4) % 8;
        var swing = phase switch { 0 => -.02m, 1 => -.01m, 2 => 0m, 3 => .01m, 4 => .03m, 5 => .02m, 6 => .01m, _ => 0m };
        // Two high-margin opening opportunities, even before the first supplier discount.
        var markup = product.Id is "tv43" or "sofa" ? 1.10m : .915m;
        return RoundMoney(product.Price * (markup + swing));
    }
    public static decimal BrandRate(MarketProgress progress, string brand)
    {
        var units = progress.OwnerSales.Where(entry => Catalog.Get(entry.Key).Brand == brand).Sum(entry => (long)entry.Value);
        return units switch { >= 100 => .10m, >= 45 => .07m, >= 20 => .04m, >= 8 => .02m, _ => 0m };
    }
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

    public static bool RivalOpen(double worldHours) => worldHours % 24 is >= 9 and < 21;

    public static double RivalPurchaseChance(StoreState state, bool playerOpen, Product product, decimal price)
    {
        if (!playerOpen) return .79;
        var cheapest = state.Items.Where(i => i.ForSale && i.Stock > 0 && i.Kind == product.Id)
            .Select(i => (decimal?)i.Price).Min();
        // An established shop keeps some loyal shoppers, but losing on price sharply reduces sales.
        return cheapest != null && cheapest < price ? Math.Max(.07, PurchaseChance(price, cheapest, .79)) : .79;
    }

    public static void RecordRivalCheckout(MarketProgress market, RivalStore rival, IReadOnlyList<(Product Product, decimal Price)> basket)
    {
        if (basket.Count == 0 || basket.Any(line => Seller(line.Product) != rival || line.Price <= 0)) return;
        if (!market.RecordedTrade.TryGetValue(rival, out var totals)) market.RecordedTrade[rival] = totals = new();
        foreach (var (product, price) in basket)
        {
            market.RivalSales[product.Id] = market.RivalSales.GetValueOrDefault(product.Id) + 1;
            totals.Revenue += price;
            totals.Cost += RivalCost(product);
        }
        totals.Transactions++;
        market.RivalRevision++;
    }
}
