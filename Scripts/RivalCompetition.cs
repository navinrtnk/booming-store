// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
namespace BoomingStore;

public sealed class RivalListing
{
    public decimal Price { get; set; }
    public bool Delisted { get; set; }
    public int UncompetitiveDays { get; set; }
    public int SignalDay { get; set; } = -1;
    public long LastPriceSample { get; set; } = -1;
    public decimal PlayerPriceTotal { get; set; }
    public int PriceSamples { get; set; }
    public int PlayerUnits { get; set; }
    public int RivalUnits { get; set; }
    public int LostToPlayer { get; set; }
    public int LostToRival { get; set; }
}

public sealed class RivalModelTrade
{
    public int Units { get; set; }
    public decimal Revenue { get; set; }
    public decimal Wholesale { get; set; }
    public decimal Retail { get; set; }
    public Dictionary<int, List<RivalSaleLot>> Days { get; set; } = [];

    internal void Record(int day, decimal price, decimal cost, decimal suggestedRetail)
    {
        Units++;
        Revenue += price;
        Wholesale += cost;
        Retail += suggestedRetail;
        if (!Days.TryGetValue(day, out var sales)) Days[day] = sales = [];
        var lot = sales.Find(line => line.Price == price && line.Wholesale == cost);
        if (lot != null) lot.Units++;
        else sales.Add(new() { Price = price, Wholesale = cost, Units = 1 });
    }

    internal bool IsValid(int today) => Units > 0 && Revenue > 0 && Wholesale > 0 && Retail > 0 && Days != null &&
        Days.All(day => day.Key >= 0 && day.Key <= today && day.Value is { Count: > 0 } &&
            day.Value.All(lot => lot is { Price: > 0 and <= 99999, Wholesale: > 0 and <= 99999, Units: > 0 }));
}

public sealed class RivalSaleLot
{
    public decimal Price { get; set; }
    public decimal Wholesale { get; set; }
    public int Units { get; set; }
}

public enum MarketNewsKind { PriceCut, PriceRise, ShopperLost, ShopperWon, ModelDropped, BrandDropped, StaffTrained, StaffHired }
public sealed record MarketNews(int Id, int Day, RivalStore Rival, MarketNewsKind Kind, string Headline, string Detail);

public static partial class NeighborhoodMarket
{
    internal const int NewsLimit = 200;
    internal const decimal RivalOpeningReserve = 30_000;
    private const int OpeningHour = 9, ClosingHour = 21, QuartersPerHour = 4, QuartersPerDay = 24 * QuartersPerHour;
    private const decimal QuarterWages = 2 * Payroll.HourlyRate / QuartersPerHour;
    private const decimal ExperiencedHireCost = 3_000m;
    private static readonly RivalStore[] RivalStores = Enum.GetValues<RivalStore>();
    private static readonly Product[] RivalProducts = Catalog.Products.Where(p => Seller(p) != null).ToArray();

    internal static RivalTrade Trade(MarketProgress market, RivalStore rival)
    {
        if (!market.RecordedTrade.TryGetValue(rival, out var trade)) market.RecordedTrade[rival] = trade = new();
        return trade;
    }

    internal static bool ValidHistory(MarketProgress market, int today) =>
        market.RecordedTrade != null && market.RecordedTrade.Count <= RivalStores.Length && market.RecordedTrade.All(pair =>
            Enum.IsDefined(pair.Key) && pair.Value is { } trade && trade.Revenue >= 0 && trade.Cost >= 0 && trade.Transactions >= 0 &&
            trade.Wages >= 0 && trade.Rent >= 0 && trade.Training >= 0 && trade.Recruitment >= 0 && trade.SalesLevel is >= 1 and <= SalesTraining.MaxLevel &&
            trade.LastTrainingDay >= -7 && trade.LastTrainingDay <= today && trade.Finances != null && trade.Finances.IsValid(today) &&
            trade.Models != null && trade.Models.Count <= RivalProducts.Length && trade.Models.All(model => Catalog.Contains(model.Key) &&
                Seller(Catalog.Get(model.Key)) == pair.Key && model.Value != null && model.Value.IsValid(today))) &&
        market.Listings != null && market.Listings.Count <= RivalProducts.Length && market.Listings.All(pair =>
            Catalog.Contains(pair.Key) && Seller(Catalog.Get(pair.Key)) != null && pair.Value is { } listing && listing.Price >= 0 &&
            listing.Price <= 99999 && listing.SignalDay >= -1 && listing.SignalDay <= today && listing.PriceSamples is >= 0 and <= QuartersPerDay &&
            listing.PlayerPriceTotal >= 0 && listing.PlayerPriceTotal <= listing.PriceSamples * 99999m &&
            listing.LastPriceSample >= -1 && listing.LastPriceSample < ((long)today + 1) * QuartersPerDay &&
            listing.PlayerUnits >= 0 && listing.RivalUnits >= 0 && listing.LostToPlayer >= 0 && listing.LostToRival >= 0 && listing.UncompetitiveDays is >= 0 and <= 7) &&
        market.News != null && market.News.Count <= NewsLimit && market.News.All(news => news != null && news.Id > 0 && news.Id < int.MaxValue &&
            news.Day >= 0 && news.Day <= today && Enum.IsDefined(news.Rival) && Enum.IsDefined(news.Kind) &&
            news.Headline is { Length: > 0 and <= 120 } && news.Detail is { Length: > 0 and <= 310 }) &&
        market.News.Zip(market.News.Skip(1)).All(pair => pair.First.Id < pair.Second.Id && pair.First.Day <= pair.Second.Day);

    public static decimal RivalSupplierRate(MarketProgress market, Product product)
    {
        if (Seller(product) is not { } rival) return RivalCostRate;
        var sold = market.RivalSales.GetValueOrDefault(product.Id);
        var models = RivalBrands[(rival, product.Brand)];
        var modelDiscount = sold switch { >= 60 => .09m, >= 30 => .065m, >= 15 => .04m, >= 5 => .02m, _ => 0m };
        var brandDiscount = VolumeBrandDiscount(models.Sum(p => (long)market.RivalSales.GetValueOrDefault(p.Id))) * .6m;
        // Preferred rates can shift to the shop that leads the model or brand.
        var modelPenalty = market.OwnerSales.GetValueOrDefault(product.Id) > RivalUnits(market, product) ? .045m : 0m;
        var ownBrand = market.OwnerSales.Where(pair => Catalog.Get(pair.Key).Brand == product.Brand).Sum(pair => (long)pair.Value);
        var brandPenalty = ownBrand > models.Sum(p => (long)RivalUnits(market, p)) ? .035m : 0m;
        return Math.Clamp(RivalCostRate - modelDiscount - brandDiscount + modelPenalty + brandPenalty, .50m, .90m);
    }

    private static readonly Dictionary<(RivalStore, string), Product[]> RivalBrands = RivalProducts
        .GroupBy(product => (Seller(product)!.Value, product.Brand)).ToDictionary(group => group.Key, group => group.ToArray());

    private static RivalListing Signal(MarketProgress market, Product product, int day)
    {
        if (!market.Listings.TryGetValue(product.Id, out var listing)) market.Listings[product.Id] = listing = new();
        if (listing.SignalDay == day) return listing;
        listing.SignalDay = day;
        listing.PlayerPriceTotal = 0;
        listing.PriceSamples = listing.PlayerUnits = listing.RivalUnits = listing.LostToPlayer = listing.LostToRival = 0;
        return listing;
    }

    public static void RecordPlayerCheckout(StoreState state, Product product)
    {
        if (state.Market is not { } market) return;
        RecordSale(market, product);
        if (RivalPrice(market, product) != null) Signal(market, product, StoreClock.CalendarDay(state)).PlayerUnits++;
    }

    public static void RecordPriceChoice(StoreState state, Product product, bool wonByPlayer)
    {
        if (state.Market is not { } market || Seller(product) is not { } rival || RivalPrice(market, product) == null) return;
        var day = StoreClock.CalendarDay(state);
        var listing = Signal(market, product, day);
        var count = wonByPlayer ? ++listing.LostToPlayer : ++listing.LostToRival;
        if (count != 1 && count % 5 != 0) return;
        PostNews(market, day, rival, wonByPlayer ? MarketNewsKind.ShopperWon : MarketNewsKind.ShopperLost,
            wonByPlayer ? "Your store had the better price" : $"{Name(rival)} had the better price",
            wonByPlayer
                ? $"{count} {(count == 1 ? "shopper passed" : "shoppers passed")} on {product.Name} next door today because you had it for less."
                : $"{count} {(count == 1 ? "shopper passed" : "shoppers passed")} on your {product.Name} today after finding a lower price next door.");
    }

    public static void ObserveCompetition(StoreState state)
    {
        if (state.Market is not { } market || !RivalOpen(state.WorldHours)) return;
        var sample = (long)(state.WorldHours * QuartersPerHour);
        if (market.LastSample == sample) return;
        market.LastSample = sample;
        var day = StoreClock.CalendarDay(state);
        foreach (var item in state.Items.Where(i => i.ForSale && !i.Used && i.Stock > 0)
            .GroupBy(i => i.Kind).Select(group => group.MinBy(i => i.Price)!))
        {
            if (RivalPrice(market, item.Product) == null) continue;
            var listing = Signal(market, item.Product, day);
            if (listing.LastPriceSample == sample) continue;
            listing.LastPriceSample = sample;
            listing.PlayerPriceTotal += item.Price;
            listing.PriceSamples++;
        }
    }

    public static void AdvanceRivals(StoreState state, double previousHour, bool simulateSkippedHours = false)
    {
        if (state.Market is not { } market || state.WorldHours <= previousHour) return;
        var previousQuarter = (long)(previousHour * QuartersPerHour);
        var currentQuarter = (long)(state.WorldHours * QuartersPerHour);
        if (previousQuarter == currentQuarter) return;
        var today = StoreClock.CalendarDay(state);
        foreach (var rival in RivalStores)
        {
            var trade = Trade(market, rival);
            for (var day = (int)(previousHour / 24); day <= today; day++)
            {
                var firstQuarter = (long)day * QuartersPerDay;
                var staffedStart = firstQuarter + OpeningHour * QuartersPerHour;
                var staffedEnd = firstQuarter + ClosingHour * QuartersPerHour;
                var start = Math.Max(previousQuarter, staffedStart);
                var end = Math.Min(currentQuarter, staffedEnd);
                var quarters = end - start;
                if (quarters > 0)
                {
                    var row = trade.Finances.ForDay(day);
                    var scheduled = (end - staffedStart) * QuarterWages;
                    var due = Math.Min(quarters * QuarterWages, scheduled - row.Wages);
                    if (due > 0) { trade.Wages += due; row.Wages += due; row.WagesPaid += due; }
                    if (simulateSkippedHours) SimulateRivalSales(market, trade, rival, day, start + 1, end);
                }
                if (day >= today || trade.Finances.Days.GetValueOrDefault(day)?.Rent > 0) continue;
                var rent = rival == RivalStore.Electronics ? 750m : 600m;
                var completed = trade.Finances.ForDay(day);
                completed.Rent = completed.RentPaid = rent;
                trade.Rent += rent;
                ReviewRival(state, trade, rival, day);
            }
        }
    }

    private static void SimulateRivalSales(MarketProgress market, RivalTrade trade, RivalStore rival, int day, long start, long end)
    {
        var offers = RivalProducts.Where(product => Seller(product) == rival)
            .Select(product => (Product: product, Price: RivalPrice(market, product)))
            .Where(offer => offer.Price != null).Select(offer => (offer.Product, Price: offer.Price!.Value)).ToArray();
        if (offers.Length == 0) return;
        for (var quarter = start; quarter <= end; quarter++)
        {
            var random = new Random(unchecked((int)quarter * 104729 + (int)rival * 103));
            var afternoon = quarter % QuartersPerDay >= 12 * QuartersPerHour;
            var chance = afternoon ? .85 : .55;
            if (random.NextDouble() < chance + (1 - chance) * .035 * (trade.SalesLevel - 1))
                SettleRivalCheckout(market, trade, day, [offers[random.Next(offers.Length)]]);
        }
    }

    private static void ReviewRival(StoreState state, RivalTrade trade, RivalStore rival, int day)
    {
        var market = state.Market!;
        var nextDay = day + 1;
        var lost = 0;
        var wellFunded = trade.Cash >= 22_000m && trade.Revenue > trade.Cost && trade.NetProfit >= -8_000m;
        foreach (var brand in RivalBrands.Where(pair => pair.Key.Item1 == rival))
        {
            var active = brand.Value.Where(p => RivalPrice(market, p) != null).ToArray();
            var dropped = new List<Product>();
            foreach (var product in active)
            {
                var listing = Signal(market, product, day);
                lost += listing.LostToPlayer;
                if (ReviewListing(state, product, listing, wellFunded, nextDay)) dropped.Add(product);
            }
            if (brand.Value.Length > 1 && dropped.Count > 0 && dropped.Count == active.Length)
                PostNews(market, nextDay, rival, MarketNewsKind.BrandDropped, $"{Name(rival)} dropped {brand.Key.Item2}", "The chain could no longer match the brand's remaining models at a workable margin.");
            else
                foreach (var product in dropped)
                    PostNews(market, nextDay, rival, MarketNewsKind.ModelDropped, $"{Name(rival)} dropped a model", $"{product.Name} is off the shelves after a week of weak sales.");
        }
        if (lost < 3 || trade.SalesLevel >= SalesTraining.MaxLevel || nextDay - trade.LastTrainingDay < 4 ||
            trade.Cash < 12_000m + SalesTraining.LevelCost) return;
        trade.LastTrainingDay = nextDay;
        if (lost >= 8 && trade.SalesLevel < 3 && trade.Cash >= 22_000m + ExperiencedHireCost)
        {
            trade.SalesLevel = 3;
            trade.Recruitment += ExperiencedHireCost;
            trade.Finances.ForDay(nextDay).Recruitment += ExperiencedHireCost;
            PostNews(market, nextDay, rival, MarketNewsKind.StaffHired, $"{Name(rival)} hired an experienced associate",
                "A Level 3 sales specialist joined the showroom to win back shoppers.");
            return;
        }
        trade.SalesLevel++;
        trade.Training += SalesTraining.LevelCost;
        trade.Finances.ForDay(nextDay).Training += SalesTraining.LevelCost;
        PostNews(market, nextDay, rival, MarketNewsKind.StaffTrained, $"{Name(rival)} trained its sales staff", $"Its sales associate reached Level {trade.SalesLevel} and can help close more purchases.");
    }

    private static bool ReviewListing(StoreState state, Product product, RivalListing listing, bool wellFunded, int day)
    {
        var market = state.Market!;
        var rival = Seller(product)!.Value;
        var current = RivalPrice(market, product)!.Value;
        var opening = OpeningPrice(product);
        var wholesale = RivalCost(market, product);
        var minimum = decimal.Ceiling(wholesale / (wellFunded ? .86m : .77m) * 100) / 100;
        var seen = listing.PriceSamples >= 2 && (listing.PlayerUnits > 0 || listing.LostToPlayer > 0);
        var playerPrice = seen ? listing.PlayerPriceTotal / listing.PriceSamples : opening;
        var threatened = seen && (playerPrice < current * .985m || listing.PlayerUnits > listing.RivalUnits);
        var target = threatened ? Math.Min(opening, playerPrice * (wellFunded ? .985m : 1m)) : opening;
        var unsustainable = threatened && playerPrice < minimum && Quote(state, product) < wholesale * .93m && listing.PlayerUnits > listing.RivalUnits;
        listing.UncompetitiveDays = unsustainable ? listing.UncompetitiveDays + 1 : 0;
        if (listing.UncompetitiveDays >= 7) return listing.Delisted = true;
        if (!threatened && seen && playerPrice <= current * 1.015m && current >= minimum) return false;
        // Limit each day's move so prices remain stable through a sales session.
        var next = Math.Max(minimum, RoundMoney(Math.Clamp(target, current - product.Price * .028m, current + product.Price * .012m)));
        if (next == current) return false;
        listing.Price = next;
        PostNews(market, day, rival, next < current ? MarketNewsKind.PriceCut : MarketNewsKind.PriceRise,
            $"{Name(rival)} {(next < current ? "cut" : "raised")} a price", $"{product.Name} moved from ${current:N2} to ${next:N2}.");
        return false;
    }

    private static void PostNews(MarketProgress market, int day, RivalStore rival, MarketNewsKind kind, string title, string detail)
    {
        var id = market.News.Count == 0 ? 1 : market.News[^1].Id + 1;
        market.News.Add(new(id, day, rival, kind, title, detail));
        if (market.News.Count > NewsLimit) market.News.RemoveAt(0);
        market.RivalRevision++;
    }
}
