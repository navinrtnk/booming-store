// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using Godot;

namespace BoomingStore;

public partial class StoreHud
{
    private static readonly Product[] MarketProducts = Catalog.Products.Where(p => p.Merchandise).ToArray();
    private static readonly RivalStore[] Rivals = Enum.GetValues<RivalStore>();
    private Action? _refreshMarketDialog;

    internal void ShowProductInfo(Product product)
    {
        if (_game.State.Market == null) return;
        var (popup, body) = MarketDialog(product.Brand + " · " + product.Name);
        body.AddChild(Wrap(product.Description, 15));
        var listings = new VBoxContainer();
        body.AddChild(listings);
        var quote = Label("", 17);
        var suggestion = Wrap("", 14);
        body.AddChild(quote);
        body.AddChild(suggestion);

        void Refresh()
        {
            if (_game.State.Market is not { } market) { popup.QueueFree(); return; }
            var hour = _game.State.WorldHours;
            var offer = NeighborhoodMarket.RivalPrice(product, hour);
            Clear(listings);
            foreach (var rival in Rivals)
            {
                var soldHere = NeighborhoodMarket.Seller(product) == rival;
                var price = soldHere && offer is { } shelfPrice ? $"${shelfPrice:N2}" : "Not listed";
                var costs = soldHere ? $" · their cost ${NeighborhoodMarket.RivalCost(product):N2}" : "";
                listings.AddChild(MarketCard($"{NeighborhoodMarket.Name(rival)}   {price}{costs}", 15));
            }
            var supplierQuote = NeighborhoodMarket.Quote(_game.State, product);
            quote.Text = $"Your next unit   ${supplierQuote:N2}  ({NeighborhoodMarket.SupplierRate(market, product):P0} of ${product.Price:N2} retail)";
            if (offer is { } rivalPrice)
            {
                var target = NeighborhoodMarket.RoundMoney(rivalPrice * .95m);
                var margin = target - supplierQuote;
                suggestion.Text = $"Price 5% below rival at ${target:N2} · ${Math.Abs(margin):N2} {(margin >= 0 ? "gross profit" : "loss")} on the next unit. Rival prices update every four store hours.";
            }
            else suggestion.Text = "Neither rival stocks this model. Your price is compared with the suggested retail price.";
            if (market.LeadingModels.Contains(product.Id)) suggestion.Text += "\nModel sales lead earned a 3-point supplier discount.";
        }

        Refresh();
        WatchMarketDialog(popup, Refresh);
        popup.PopupCentered(new(570, 245));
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

    private static VBoxContainer ReportPage(TabContainer tabs, string title)
    {
        var scroll = new ScrollContainer { Name = title, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        tabs.AddChild(scroll);
        var rows = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        rows.AddThemeConstantOverride("separation", 3);
        scroll.AddChild(rows);
        return rows;
    }

    private static void ReportRow(VBoxContainer rows, bool heading, params string[] values)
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
            else { cell.CustomMinimumSize = new(104, 0); cell.HorizontalAlignment = HorizontalAlignment.Center; }
            cell.TooltipText = values[i];
            row.AddChild(cell);
        }
    }
}
