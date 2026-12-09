// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using Godot;

namespace BoomingStore;

public partial class StoreHud
{
    private static readonly Product[] MarketProducts = Catalog.Products.Where(p => p.Merchandise).ToArray();
    private static readonly RivalStore[] Rivals = Enum.GetValues<RivalStore>();
    private Action? _refreshMarketDialog;

    internal void ShowProductInfo(Product product, StoreItem? display = null)
    {
        if (_game.State.Market == null) return;
        var (popup, body) = MarketDialog(product.Brand + " · " + product.Name);
        body.AddChild(Wrap(product.Description, 15));
        var rows = new VBoxContainer();
        body.AddChild(rows);
        var margin = Wrap("", 14);
        var nextUnit = Wrap("", 22);
        nextUnit.AddThemeFontOverride("font", new FontVariation { BaseFont = nextUnit.GetThemeFont("font"), VariationEmbolden = 0.7f });
        var supplierRate = Wrap("", 14);
        var preference = Wrap("", 14);
        body.AddChild(margin);
        body.AddChild(nextUnit);
        body.AddChild(supplierRate);
        body.AddChild(preference);

        void Refresh()
        {
            if (_game.State.Market is not { } market) { popup.QueueFree(); return; }
            var info = NeighborhoodMarket.InspectUnit(_game.State, product, display);
            Clear(rows);
            ReportRow(rows, true, 145, "Store", "Shelf price", "Lifetime units");
            var shelfPrice = info.Price is { } price ? $"${price:N2}" : "No display";
            if (info.Price != null && !info.InStock) shelfPrice += " · empty";
            if (info.InStock && info.Used) shelfPrice += " · used";
            ReportRow(rows, false, 145, "Your shop", shelfPrice, info.UnitsSold.ToString("N0"));
            foreach (var rival in Rivals)
                ReportRow(rows, false, 145, NeighborhoodMarket.Name(rival),
                    info.Seller == rival && info.RivalPrice is { } rivalPrice ? $"${rivalPrice:N2}" : "Not listed",
                    (info.Seller == rival ? info.RivalUnits : 0).ToString("N0"));

            margin.Text = info.GrossProfit switch
            {
                > 0 => $"Current gross profit per unit  ${info.GrossProfit:N2}",
                < 0 => $"Current gross loss per unit  ${-info.GrossProfit:N2}",
                0 => "Current gross profit per unit  $0.00",
                _ => "Current gross profit per unit  No stock"
            };
            nextUnit.Text = $"Next unit from supplier  ${info.NextCost:N2}";
            supplierRate.Text = $"{NeighborhoodMarket.SupplierRate(market, product):P0} of suggested retail";
            if (market.LeadingModels.Contains(product.Id))
                supplierRate.Text += " · Includes a 3-point model sales lead discount.";

            preference.Text = "Customer preference by price\n" + DescribeUnitPrices(info);
            if (info.PurchaseChance is { } chance)
            {
                preference.Text += $"\nEstimated chance of buying after browsing   Your shop {chance:P0}";
                if (info.RivalChance is { } rivalChance && info.Seller is { } competitor)
                    preference.Text += $" · {NeighborhoodMarket.Name(competitor)} {rivalChance:P0}";
                preference.Text += "\nEstimates assume both stores are open. Mood and offers can change the result.";
            }
        }

        Refresh();
        WatchMarketDialog(popup, Refresh);
        popup.PopupCentered(new(655, 380));
    }

    private static string DescribeUnitPrices(UnitMarketInfo info)
    {
        if (info.RivalPrice is not { } rivalPrice || info.Seller is not { } seller)
            return "Neither rival lists this model.";
        var rival = NeighborhoodMarket.Name(seller);
        if (!info.InStock || info.Price is not { } price)
            return $"Your shop has no stock to compare with {rival}.";
        if (price == rivalPrice) return $"Price tie with {rival}.";
        var cheaperStore = price < rivalPrice ? "Your shop" : rival;
        return $"{cheaperStore} has the lower price by ${Math.Abs(price - rivalPrice):N2}.";
    }

    internal void ShowSalesOverview()
    {
        if (_game.State.Market == null) return;
        var (popup, body) = MarketDialog("Neighborhood sales");
        body.AddChild(Wrap("Lifetime units sold by model and brand. Your supplier discounts apply to future orders.", 14));
        var rivalSummary = Wrap("", 13);
        body.AddChild(rivalSummary);
        var tabs = new TabContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        body.AddChild(tabs);
        var models = ReportPage(tabs, "Products");
        var brands = ReportPage(tabs, "Brands");

        void Refresh()
        {
            if (_game.State.Market is not { } market) { popup.QueueFree(); return; }
            rivalSummary.Text = string.Join("  •  ", Rivals.Select(rival =>
            {
                var trade = market.RecordedTrade.GetValueOrDefault(rival);
                return $"{NeighborhoodMarket.Name(rival)} · {trade?.Transactions ?? 0:N0} checkouts · ${trade?.Revenue ?? 0:N2} sales";
            }));
            Clear(models);
            ReportRow(models, true, "Product", "Your shop", "Volt & Vision", "Form House", "Your cost rate");
            foreach (var p in MarketProducts.OrderBy(p => p.Brand).ThenBy(p => p.Name))
            {
                var ownUnits = market.OwnerSales.GetValueOrDefault(p.Id);
                var leader = NeighborhoodMarket.Seller(p) != null && ownUnits > NeighborhoodMarket.RivalUnits(market, p);
                ReportRow(models, false, p.Brand + " · " + p.Name, ownUnits.ToString("N0") + (leader ? " · Lead" : ""),
                    RivalCount(p, RivalStore.Electronics), RivalCount(p, RivalStore.Furniture), NeighborhoodMarket.SupplierRate(market, p).ToString("P0"));
            }

            Clear(brands);
            ReportRow(brands, true, "Brand", "Your shop", "Volt & Vision", "Form House", "Brand discount");
            foreach (var brand in MarketProducts.GroupBy(p => p.Brand).OrderBy(group => group.Key))
                ReportRow(brands, false, brand.Key, brand.Sum(p => (long)market.OwnerSales.GetValueOrDefault(p.Id)).ToString("N0"),
                    BrandCount(brand, RivalStore.Electronics), BrandCount(brand, RivalStore.Furniture), NeighborhoodMarket.BrandRate(market, brand.Key).ToString("P0"));

            string RivalCount(Product p, RivalStore rival) => NeighborhoodMarket.Seller(p) == rival ? NeighborhoodMarket.RivalUnits(market, p).ToString("N0") : "—";
            string BrandCount(IEnumerable<Product> products, RivalStore rival) =>
                products.Where(p => NeighborhoodMarket.Seller(p) == rival).Sum(p => (long)NeighborhoodMarket.RivalUnits(market, p)).ToString("N0");
        }

        Refresh();
        WatchMarketDialog(popup, Refresh);
        popup.PopupCentered(new(793, 590));
    }

    private (AcceptDialog Popup, VBoxContainer Body) MarketDialog(string title)
    {
        var popup = new AcceptDialog { Title = title, OkButtonText = "Done", Exclusive = true };
        _root.AddChild(popup);
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", Box(Paper, 9));
        popup.AddChild(panel);
        var body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", 10);
        panel.AddChild(body);
        popup.Confirmed += popup.QueueFree;
        popup.Canceled += popup.QueueFree;
        return (popup, body);
    }

    private void WatchMarketDialog(AcceptDialog popup, Action refresh)
    {
        var lastHour = (int)_game.State.WorldHours;
        var lastSales = _game.State.Sales;
        var lastMarket = _game.State.Market;
        var lastRivalRevision = lastMarket?.RivalRevision ?? 0;
        Action update = () =>
        {
            var hour = (int)_game.State.WorldHours;
            var sales = _game.State.Sales;
            var rivalRevision = _game.State.Market?.RivalRevision ?? 0;
            if (hour == lastHour && sales == lastSales && _game.State.Market == lastMarket && rivalRevision == lastRivalRevision) return;
            lastRivalRevision = rivalRevision;
            lastHour = hour;
            lastSales = sales;
            lastMarket = _game.State.Market;
            refresh();
        };
        _refreshMarketDialog = update;
        popup.TreeExited += () => { if (_refreshMarketDialog == update) _refreshMarketDialog = null; };
    }

    private static PanelContainer MarketCard(string text, int size)
    {
        var card = new PanelContainer();
        card.AddThemeStyleboxOverride("panel", Box(new("e9edf4")));
        card.AddChild(Label(text, size));
        return card;
    }

    private static VBoxContainer ReportPage(Control parent, string title)
    {
        var scroll = new ScrollContainer { Name = title, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        parent.AddChild(scroll);
        var rows = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        rows.AddThemeConstantOverride("separation", 3);
        scroll.AddChild(rows);
        return rows;
    }

    private static void ReportRow(VBoxContainer rows, bool heading, params string[] values) => ReportRow(rows, heading, 104, values);

    private static void ReportRow(VBoxContainer rows, bool heading, int columnWidth, params string[] values)
    {
        var card = new PanelContainer();
        var shade = rows.GetChildCount() % 2 == 0 ? new Color("e9edf4") : Paper;
        card.AddThemeStyleboxOverride("panel", Box(heading ? Ink : shade, 5));
        rows.AddChild(card);
        var row = new HBoxContainer();
        card.AddChild(row);
        for (var i = 0; i < values.Length; i++)
        {
            var cell = Label(values[i], heading ? 13 : 14, heading ? Paper : Ink);
            if (i == 0) cell.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            else { cell.CustomMinimumSize = new(columnWidth, 0); cell.HorizontalAlignment = HorizontalAlignment.Center; }
            cell.TooltipText = values[i];
            row.AddChild(cell);
        }
    }
}
