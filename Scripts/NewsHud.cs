// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using Godot;

namespace BoomingStore;

public partial class StoreHud
{
    private Button _newsButton = null!;
    private PanelContainer _newsAlert = null!;
    private Label _newsTitle = null!, _newsDetail = null!;
    private Tween? _newsAnimation;
    private AcceptDialog? _newsHistory;
    private VBoxContainer? _newsRows;
    private MarketProgress? _newsMarket;
    private int _lastNews;
    private const float AlertLeft = -380, AlertRight = -24;

    private void BuildNewsAlert()
    {
        _newsAlert = new PanelContainer { Name = "MarketNewsAlert", MouseFilter = Control.MouseFilterEnum.Stop };
        _newsAlert.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomRight);
        _newsAlert.OffsetLeft = AlertLeft;
        _newsAlert.OffsetRight = AlertRight;
        _newsAlert.OffsetTop = -242;
        _newsAlert.OffsetBottom = -90;
        _newsAlert.AddThemeStyleboxOverride("panel", Box(Paper, 11, true));
        var content = new VBoxContainer();
        content.AddThemeConstantOverride("separation", 7);
        _newsAlert.AddChild(content);
        var actions = new HBoxContainer();
        content.AddChild(actions);
        var heading = Label("NEIGHBORHOOD NEWS", 11, Accent);
        heading.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        heading.VerticalAlignment = VerticalAlignment.Center;
        actions.AddChild(heading);
        var close = Button("×", DismissNewsAlert, "Dismiss this news alert");
        close.CustomMinimumSize = new(34, 26);
        actions.AddChild(close);
        content.AddChild(_newsTitle = Wrap("", 17, Ink));
        content.AddChild(_newsDetail = Wrap("", 14));
        _newsAlert.Hide();
        _root.AddChild(_newsAlert);
        _panels.Add(_newsAlert);
    }

    private void RefreshNews()
    {
        var market = _game.State.Market;
        _newsButton.Visible = market != null;
        var newest = market?.News.LastOrDefault()?.Id ?? 0;
        if (market != _newsMarket)
        {
            _newsMarket = market;
            _lastNews = newest;
            _newsAnimation?.Kill();
            _newsAlert.Hide();
            RefreshNewsHistory();
            return;
        }
        if (market == null || newest <= _lastNews) return;
        RefreshNewsHistory();
        if (Compact || _newsHistory is { Visible: true }) { _lastNews = newest; return; }

        var pending = market.News.Where(news => news.Id > _lastNews).ToArray();
        var first = pending[0];
        _lastNews = newest;
        _newsTitle.Text = first.Headline;
        _newsDetail.Text = pending.Length == 1 ? first.Detail : $"{first.Detail}\n+{pending.Length - 1} more in News";

        _newsAnimation?.Kill();
        _newsAlert.OffsetLeft = AlertLeft + 54;
        _newsAlert.OffsetRight = AlertRight + 54;
        _newsAlert.Modulate = new Color(1, 1, 1, 0);
        _newsAlert.Show();
        var tween = _newsAnimation = CreateTween().SetParallel().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(_newsAlert, "offset_left", AlertLeft, .27);
        tween.TweenProperty(_newsAlert, "offset_right", AlertRight, .27);
        tween.TweenProperty(_newsAlert, "modulate:a", 1f, .23);
        tween.Chain().TweenInterval(5.5);
        tween.Chain().TweenCallback(Callable.From(DismissNewsAlert));
    }

    private void DismissNewsAlert()
    {
        if (!_newsAlert.Visible) return;
        _newsAnimation?.Kill();
        var tween = _newsAnimation = CreateTween().SetParallel().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);
        tween.TweenProperty(_newsAlert, "offset_left", AlertLeft + 42, .20);
        tween.TweenProperty(_newsAlert, "offset_right", AlertRight + 42, .20);
        tween.TweenProperty(_newsAlert, "modulate:a", 0f, .20);
        tween.Finished += _newsAlert.Hide;
    }

    internal void ShowNews()
    {
        var (popup, body) = MarketDialog("Neighborhood news");
        _newsHistory = popup;
        _newsRows = ReportPage(body, "NewsHistory");
        popup.TreeExited += () =>
        {
            if (_newsHistory != popup) return;
            _newsHistory = null;
            _newsRows = null;
        };
        RefreshNewsHistory();
        DismissNewsAlert();
        popup.PopupCentered(new(610, 490));
    }

    private void RefreshNewsHistory()
    {
        if (_newsRows == null) return;
        Clear(_newsRows);
        if (_game.State.Market is not { News.Count: > 0 } market)
        {
            _newsRows.AddChild(Wrap("No neighborhood news yet.", 15));
            return;
        }
        for (var i = market.News.Count - 1; i >= 0; i--)
        {
            var news = market.News[i];
            var card = new PanelContainer();
            card.AddThemeStyleboxOverride("panel", Box(new("e9edf4"), 8));
            var text = new VBoxContainer();
            text.AddChild(Label($"DAY {news.Day + 1}  ·  {NeighborhoodMarket.Name(news.Rival)}", 11, Accent));
            text.AddChild(Wrap(news.Headline, 16, Ink));
            text.AddChild(Wrap(news.Detail, 14));
            card.AddChild(text);
            _newsRows.AddChild(card);
        }
    }
}
