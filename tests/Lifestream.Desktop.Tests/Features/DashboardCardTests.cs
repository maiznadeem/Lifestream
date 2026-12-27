using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Lifestream.Client.Features.Dashboard;
using Lifestream.Desktop.Features.Dashboard;
using Lifestream.Desktop.Theme;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using ThemeMode = Lifestream.Client.Common.ThemeMode;

namespace Lifestream.Desktop.Tests.Features;

/// <summary>
/// 2.2 dashboard: each panel sits on a card with an ambient shadow behind it (never on the panel), rises on hover and comes back to exactly 0, the
/// four cards enter once per visit (not on a refresh), and the chart's colours, grid and labels are the theme's tokens in both themes.
/// </summary>
[Collection("Wpf")]
public sealed class DashboardCardTests
{
    private static readonly string[] CardNames = ["AttentionCard", "TodayCard", "StockCard", "ChartCard"];

    [Fact]
    public void Cards_EnterOncePerVisit_NotOnARefresh_AndEndAtRest()
    {
        var f = StaHost.Run(() =>
        {
            ThemeService.Apply(ThemeMode.Light);
            using var rig = FeatureHarness.NewRig();
            var vm = FeatureHarness.Create<DashboardViewModel>(rig);
            var view = FeatureHarness.DashboardView(vm);
            var stage = Hosted.Stage(view);
            using var host = Hosted.Create(stage, 1440, 900, animations: true);
            host.Settle(50);
            var beforeData = view.EntranceCount;
            Hosted.Await(() => vm.LoadAsync());
            host.Settle(30);
            var moving = view.Cards.Count(c => c.HasAnimatedProperties);
            host.Settle(700);
            var first = view.EntranceCount;
            var rest = view.Cards.Select(c => (c.Opacity, Y: (c.RenderTransform as TranslateTransform)?.Y ?? 0)).ToList();

            Hosted.Await(() => vm.LoadAsync()); // a refresh
            host.Settle(100);
            var refreshed = view.EntranceCount;

            stage.Children.Remove(view); // leave the page...
            host.Settle(50);
            stage.Children.Add(view); // ...and come back: a new visit
            host.Settle(700);
            return (beforeData, moving, first, rest, refreshed, again: view.EntranceCount);
        });

        Assert.Equal(0, f.beforeData); // nothing enters before the page is ready
        Assert.Equal(4, f.moving);
        Assert.Equal(1, f.first);
        Assert.All(f.rest, r => Assert.Equal((1.0, 0.0), r));
        Assert.Equal(1, f.refreshed);
        Assert.Equal(2, f.again);
    }

    [Fact]
    public void Cards_WithAnimationsOff_DoNotEnter()
    {
        var count = StaHost.Run(() =>
        {
            ThemeService.Apply(ThemeMode.Light);
            using var rig = FeatureHarness.NewRig();
            var vm = FeatureHarness.Create<DashboardViewModel>(rig);
            var view = FeatureHarness.DashboardView(vm);
            using var host = Hosted.Create(view, 1440, 900, animations: false);
            Hosted.Await(() => vm.LoadAsync());
            host.Settle(50);
            return (view.EntranceCount, Moving: view.Cards.Any(c => c.HasAnimatedProperties));
        });

        Assert.Equal((0, false), count);
    }

    [Fact]
    public void Card_Hover_RaisesTwo_DeepensTheShadow_AndComesBackToExactlyZero_TheShadowIsBehindThePanel()
    {
        var f = StaHost.Run(() =>
        {
            ThemeService.Apply(ThemeMode.Light);
            using var rig = FeatureHarness.NewRig();
            var vm = FeatureHarness.Create<DashboardViewModel>(rig);
            var view = FeatureHarness.DashboardView(vm);
            using var host = Hosted.Create(view, 1440, 900, animations: true);
            Hosted.Await(() => vm.LoadAsync());
            host.Settle(700);
            var card = host.Find<DashboardCard>("StockCard");
            card.SetLifted(true);
            host.Settle(400);
            var raised = (card.IsLifted, card.LiftOffset, card.HoverShadowOpacity);
            card.SetLifted(false);
            host.Settle(400);
            var down = (card.IsLifted, card.LiftOffset, card.HoverShadowOpacity);

            var shadows = CardNames.Select(n => host.Find<DashboardCard>(n)).Select(c => (Border)c.Template.FindName("RestShadow", c)).ToList();
            var effect = (DropShadowEffect)shadows[0].Effect;
            var hover = (DropShadowEffect)((Border)card.Template.FindName("HoverShadow", card)).Effect;
            return (raised, down, Empty: shadows.All(s => s.Child is null), effect.Color, effect.BlurRadius, effect.ShadowDepth, effect.Opacity, Hover: (hover.BlurRadius, hover.ShadowDepth, hover.Opacity),
                Shadow: ThemeService.ColorOf("Color.CardShadow"), Lift: (double)view.FindResource("Motion.CardLift"),
                Tokens: ((double)view.FindResource("Elevation.Card.Blur"), (double)view.FindResource("Elevation.Card.Offset"), (double)view.FindResource("Elevation.Card.Opacity")),
                HoverTokens: ((double)view.FindResource("Elevation.CardHover.Blur"), (double)view.FindResource("Elevation.CardHover.Offset"), (double)view.FindResource("Elevation.CardHover.Opacity")));
        });

        Assert.Equal((true, f.Lift, 1.0), f.raised);
        Assert.Equal(2, f.Lift);
        Assert.Equal((false, 0.0, 0.0), f.down);
        Assert.True(f.Empty, "the shadow borders hold nothing: the effect never renders the panel's text");
        Assert.Equal(f.Shadow, f.Color);
        Assert.Equal(f.Tokens, (f.BlurRadius, f.ShadowDepth, f.Opacity));
        Assert.Equal(f.HoverTokens, f.Hover);
    }

    [Theory]
    [InlineData("light")]
    [InlineData("dark")]
    public void Chart_SeriesGridAndLabels_AreTheThemesTokens(string theme)
    {
        var f = StaHost.Run(() =>
        {
            ThemeService.Apply(theme == "dark" ? ThemeMode.Dark : ThemeMode.Light);
            using var rig = FeatureHarness.NewRig();
            var vm = FeatureHarness.Create<DashboardViewModel>(rig);
            var view = FeatureHarness.DashboardView(vm);
            using var host = Hosted.Create(view, 1440, 900);
            Hosted.Await(() => vm.LoadAsync());
            host.Settle(200);
            var chart = view.DonationChart;
            static string Hex(SkiaSharp.SKColor c) => $"#{c.Alpha:X2}{c.Red:X2}{c.Green:X2}{c.Blue:X2}";
            static string Token(string key) => ThemeService.ColorOf(key).ToString(System.Globalization.CultureInfo.InvariantCulture);
            var series = chart.Series.ToList();
            var donated = (SolidColorPaint)((LineSeries<int>)series[0]).Stroke!;
            var issued = (SolidColorPaint)((LineSeries<int>)series[1]).Stroke!;
            var y = (Axis)chart.YAxes.First();
            var x = (Axis)chart.XAxes.First();
            return (Donated: Hex(donated.Color), Issued: Hex(issued.Color), Grid: Hex(((SolidColorPaint)y.SeparatorsPaint!).Color), YText: Hex(((SolidColorPaint)y.LabelsPaint!).Color),
                XText: Hex(((SolidColorPaint)x.LabelsPaint!).Color), Background: ((SolidColorBrush)chart.Background).Color.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Chart1: Token("Color.Chart1"), Chart2: Token("Color.Chart2"), ChartGrid: Token("Color.ChartGrid"), ChartText: Token("Color.ChartText"), Layer: Token("Color.Layer"));
        });

        Assert.Equal(f.Chart1, f.Donated);
        Assert.Equal(f.Chart2, f.Issued);
        Assert.Equal(f.ChartGrid, f.Grid);
        Assert.Equal(f.ChartText, f.YText);
        Assert.Equal(f.ChartText, f.XText);
        Assert.Equal(f.Layer, f.Background);
    }
}
