using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Path = System.Windows.Shapes.Path;
using Lifestream.Client.Auth;
using Lifestream.Client.Tests.Fakes;
using Lifestream.Desktop.Auth;
using Lifestream.Desktop.Theme;
using ThemeMode = Lifestream.Client.Common.ThemeMode;

namespace Lifestream.Desktop.Tests.RedesignA;

/// <summary>
/// 2.2 "Ruby" sign-in: the hero's drifting stream runs only while animations are on and the view is loaded and shown; the form's entrance leaves every
/// part at rest (opacity 1, translate 0) with the keyboard in the username field from the start; the hero's words meet 4.5:1 on every stop of the
/// gradient, computed from the theme's own tokens; and the wordmark is one text, "Lifestream", in two inks. Off-screen; no window is shown.
/// </summary>
[Collection("Wpf")]
public sealed class RubySignInTests
{
    private static LoginView NewView(Rig rig) => new() { DataContext = rig.Get<LoginViewModel>() };

    private static bool AnyWaveAnimated(HeroWaves waves) =>
        waves.Children.OfType<Path>().Any(p => p.RenderTransform is TranslateTransform { HasAnimatedProperties: true });

    [Fact]
    public void HeroWaves_WithAnimationsOff_NeverStart_AndStandStill()
    {
        var f = StaHost.Run(() =>
        {
            ThemeService.Apply(ThemeMode.Light);
            using var rig = new Rig(dispatcher: WpfTestUi.Dispatcher());
            var view = NewView(rig);
            using var host = Hosted.Create(view, 1440, 900, animations: false);
            host.Settle(400);
            var waves = host.Find<HeroWaves>("Waves");
            var shifts = waves.Children.OfType<Path>().Select(p => ((TranslateTransform)p.RenderTransform).X).ToList();
            return (waves.IsVisible, waves.IsRunning, Animated: AnyWaveAnimated(waves), Count: waves.Children.Count, Shifts: shifts, Cached: waves.Children.OfType<Path>().All(p => p.CacheMode is BitmapCache));
        });

        Assert.True(f.IsVisible);
        Assert.Equal(4, f.Count);
        Assert.True(f.Cached, "every ribbon is cached as a bitmap");
        Assert.False(f.IsRunning);
        Assert.False(f.Animated);
        Assert.All(f.Shifts, x => Assert.Equal(0, x));
    }

    [Fact]
    public void HeroWaves_WithAnimationsOn_Drift_AndStopWhenTheHeroFolds_AndWhenTheViewUnloads()
    {
        var f = StaHost.Run(() =>
        {
            ThemeService.Apply(ThemeMode.Light);
            using var rig = new Rig(dispatcher: WpfTestUi.Dispatcher());
            var view = NewView(rig);
            var stage = Hosted.Stage(view);
            using var host = Hosted.Create(stage, 1440, 900, animations: true);
            host.Settle(300);
            var waves = host.Find<HeroWaves>("Waves");
            var running = (waves.IsRunning, AnyWaveAnimated(waves));

            host.Layout(700, 900); // narrower than the wide layout: the hero folds away
            host.Settle(150);
            var folded = (waves.IsVisible, waves.IsRunning, AnyWaveAnimated(waves));

            host.Layout(1440, 900);
            host.Settle(150);
            var back = waves.IsRunning;

            stage.Children.Remove(view);
            host.Settle(150);
            var unloaded = (view.IsLoaded, waves.IsRunning, AnyWaveAnimated(waves));
            return (running, folded, back, unloaded);
        });

        Assert.Equal((true, true), f.running);
        Assert.Equal((false, false, false), f.folded);
        Assert.True(f.back, "the stream starts again when the hero is shown again");
        Assert.Equal((false, false, false), f.unloaded);
    }

    [Fact]
    public void HeroWaves_RibbonsLoopByExactlyOnePeriod_AndStayInTheLowerHalf()
    {
        var f = StaHost.Run(() =>
        {
            var geometry = (PathGeometry)HeroWaves.WaveGeometry(300, 20);
            // Three equal periods of 300: the same point a third and two thirds along the length is one and two periods on, at the same height.
            Point At(double fraction)
            {
                geometry.GetPointAtFractionLength(fraction, out var point, out _);
                return point;
            }

            return (geometry.Bounds, Points: new[] { At(0), At(1.0 / 3), At(2.0 / 3), At(1.0 / 12), At(5.0 / 12) });
        });

        Assert.Equal(0, f.Bounds.Left, 3);
        Assert.Equal(900, f.Bounds.Right, 3); // three periods: one to show, one to move through, one for the phase
        Assert.Equal(-20, f.Bounds.Top, 1);
        Assert.Equal(20, f.Bounds.Bottom, 1);
        Assert.Equal(300, f.Points[1].X, 1);
        Assert.Equal(600, f.Points[2].X, 1);
        Assert.Equal(f.Points[0].Y, f.Points[1].Y, 1);
        Assert.Equal(f.Points[1].Y, f.Points[2].Y, 1);
        Assert.Equal(f.Points[3].X + 300, f.Points[4].X, 1);
        Assert.Equal(f.Points[3].Y, f.Points[4].Y, 1);
        Assert.True(HeroWaves.TopShare >= 0.5);
    }

    [Fact]
    public void Entrance_FocusIsInTheUsernameAtOnce_AndEveryPartIsAtRestWhenItEnds()
    {
        var f = StaHost.Run(() =>
        {
            ThemeService.Apply(ThemeMode.Light);
            using var rig = new Rig(dispatcher: WpfTestUi.Dispatcher());
            var view = NewView(rig);
            var box = (TextBox)view.FindName("UsernameBox");
            bool Focused() => box.IsKeyboardFocused || FocusManager.GetFocusedElement(FocusManager.GetFocusScope(box)) == box;

            // Read in the view's own Loaded, right after its handler (attached first, by InitializeComponent) has run: no time has passed.
            (bool IsEntering, bool Focused, bool Moving) during = default;
            view.Loaded += (_, _) => during = (view.IsEntering, Focused(), view.EntranceParts.Any(p => p.HasAnimatedProperties));
            using var host = Hosted.Create(view, 1440, 900, animations: true);
            Hosted.PumpUntil(() => view.IsLoaded, 3000);
            Hosted.PumpUntil(() => !view.IsEntering, 3000);
            host.Settle(100);
            var mark = host.Find<FrameworkElement>("HeroMark");
            var scale = (ScaleTransform)mark.RenderTransform;
            var parts = view.EntranceParts.Select(p => (p.Opacity, Y: (p.RenderTransform as TranslateTransform)?.Y ?? 0, p.HasAnimatedProperties)).ToList();
            return (during, after: Focused(), parts, Mark: (mark.Opacity, scale.ScaleX, scale.ScaleY, mark.HasAnimatedProperties));
        });

        Assert.True(f.during.IsEntering, "the entrance plays when animations are on");
        Assert.True(f.during.Moving);
        Assert.True(f.during.Focused, "the username field has the focus while the entrance is still playing");
        Assert.True(f.after);
        Assert.Equal(6, f.parts.Count);
        Assert.All(f.parts, p => Assert.Equal((1.0, 0.0, false), p));
        Assert.Equal((1.0, 1.0, 1.0, false), f.Mark);
    }

    [Fact]
    public void Entrance_WithAnimationsOff_MovesNothing()
    {
        var f = StaHost.Run(() =>
        {
            ThemeService.Apply(ThemeMode.Light);
            using var rig = new Rig(dispatcher: WpfTestUi.Dispatcher());
            var view = NewView(rig);
            using var host = Hosted.Create(view, 1440, 900, animations: false);
            host.Settle(20);
            return (view.IsEntering, Moving: view.EntranceParts.Any(p => p.HasAnimatedProperties || p.Opacity != 1), Mark: host.Find<FrameworkElement>("HeroMark").HasAnimatedProperties);
        });

        Assert.Equal((false, false, false), f);
    }

    [Fact]
    public void Wordmark_IsOneText_Lifestream_LifeInInk_StreamInBrandText()
    {
        var f = StaHost.Run(() =>
        {
            ThemeService.Apply(ThemeMode.Light);
            using var rig = new Rig(dispatcher: WpfTestUi.Dispatcher());
            using var host = Hosted.Create(NewView(rig), 1440, 900);
            host.Settle(50);
            var wordmark = host.Find<TextBlock>("Wordmark");
            var runs = wordmark.Inlines.OfType<Run>().Select(r => (r.Text, ((SolidColorBrush)r.Foreground).Color)).ToList();
            var name = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(wordmark)!.GetName();
            return (Text: new TextRange(wordmark.ContentStart, wordmark.ContentEnd).Text, Name: name, runs, Ink: ThemeService.ColorOf("Color.Ink"), Brand: ThemeService.ColorOf("Color.BrandText"));
        });

        Assert.Equal("Lifestream", f.Text);
        Assert.Equal("Lifestream", f.Name); // a screen reader hears one word
        Assert.Equal([("Life", f.Ink), ("stream", f.Brand)], f.runs);
    }

    /// <summary>The colour of <paramref name="top"/> laid over <paramref name="under"/> (straight alpha).</summary>
    private static Color Over(Color top, Color under, double opacity = 1)
    {
        var a = top.A / 255.0 * opacity;
        byte Mix(byte t, byte u) => (byte)Math.Round((t * a) + (u * (1 - a)));
        return Color.FromRgb(Mix(top.R, under.R), Mix(top.G, under.G), Mix(top.B, under.B));
    }

    private static double Luminance(Color c)
    {
        static double Channel(byte v)
        {
            var s = v / 255.0;
            return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(c.R)) + (0.7152 * Channel(c.G)) + (0.0722 * Channel(c.B));
    }

    private static double Contrast(Color a, Color b)
    {
        var (l1, l2) = (Luminance(a), Luminance(b));
        return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
    }

    [Theory]
    [InlineData("light")]
    [InlineData("dark")]
    public void HeroText_MeetsFourAndAHalfToOne_OnEveryStopOfTheGradient_OverTheStreamToo_OnTheCard(string theme)
    {
        var f = StaHost.Run(() =>
        {
            ThemeService.Apply(theme == "dark" ? ThemeMode.Dark : ThemeMode.Light);
            using var rig = new Rig(dispatcher: WpfTestUi.Dispatcher());
            using var host = Hosted.Create(NewView(rig), 1440, 900);
            host.Settle(50);
            var hero = host.Find<FrameworkElement>("Hero");
            var card = host.Find<FrameworkElement>("HeroCard");
            Color C(string key) => ThemeService.ColorOf(key);
            var onHero = C("Color.OnHero");
            var onHero2 = C("Color.OnHero2");

            // Which ink each visible hero text uses, and whether it is on the card.
            var texts = host.All<TextBlock>().Where(t => t.IsVisible && hero.IsAncestorOf(t))
                .Select(t => (t.Text, Ink: ((SolidColorBrush)t.Foreground).Color, OnCard: card.IsAncestorOf(t))).ToList();

            // Every background a hero text can be on: each stop bare (the brand lines sit above the stream), and for the card each stop, with and
            // without both ribbons of the stream under it, under the card's plum scrim (HeroEnd at 40 %) and its frosted fill.
            var stops = new[] { C("Color.HeroStart"), C("Color.HeroMid"), C("Color.HeroEnd") };
            var streamed = stops.Concat(stops.Select(s => Over(C("Color.HeroWave2"), Over(C("Color.HeroWave"), s)))).ToList();
            var cardGrounds = streamed.Select(s => Over(C("Color.HeroCard"), Over(C("Color.HeroEnd"), s, 0.4))).ToList();
            var worst = new List<(string Text, double Ratio)>();
            foreach (var (text, ink, onCard) in texts)
            {
                var grounds = onCard ? cardGrounds : stops.ToList();
                worst.Add((text, grounds.Min(g => Contrast(Over(ink, g), g))));
            }

            return (texts, worst, onHero, onHero2);
        });

        Assert.NotEmpty(f.texts);
        Assert.All(f.texts, t => Assert.True(t.Ink == f.onHero || t.Ink == f.onHero2, $"\"{t.Text}\" is not in OnHero or OnHero2"));
        Assert.Contains(f.texts, t => !t.OnCard); // the brand lines
        Assert.Contains(f.texts, t => t.OnCard); // the matrix
        Assert.All(f.worst, w => Assert.True(w.Ratio >= 4.5, $"\"{w.Text}\" is {w.Ratio:0.00}:1 on its lightest ground"));
    }

    [Fact]
    public void HeroBrandRow_SitsAboveTheStream_AndTheHeroFillsItsColumn()
    {
        var f = StaHost.Run(() =>
        {
            ThemeService.Apply(ThemeMode.Light);
            using var rig = new Rig(dispatcher: WpfTestUi.Dispatcher());
            var results = new List<(int W, int H, double BrandBottom, double StreamTop, bool BrandShown)>();
            foreach (var (w, h) in new[] { (1440, 900), (1920, 1080), (1135, 755), (1024, 700) })
            {
                var view = NewView(rig);
                using var host = Hosted.Create(view, w, h);
                host.Settle(50);
                var hero = host.Find<FrameworkElement>("Hero");
                var brand = host.Find<FrameworkElement>("HeroBrand");
                var waves = host.Find<HeroWaves>("Waves");
                results.Add((w, h, brand.IsVisible ? Hosted.BoundsOf(brand, hero).Bottom : 0, waves.StreamTop, brand.IsVisible));
            }

            return results;
        });

        Assert.All(f, r => Assert.True(r.BrandBottom <= r.StreamTop, $"{r.W}x{r.H}: the brand row ends at {r.BrandBottom}, the stream starts at {r.StreamTop}"));
        Assert.True(f[0].BrandShown && f[1].BrandShown && f[2].BrandShown, "the brand row is shown at 1135 x 755 and larger");
    }
}
