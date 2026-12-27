using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Lifestream.Client.Common;
using Lifestream.Client.Shell;
using Lifestream.Client.Tests.Fakes;
using Lifestream.Contracts.Auth;
using Lifestream.Desktop.Shell;
using Lifestream.Desktop.Theme;

namespace Lifestream.Desktop.Tests.RedesignA;

/// <summary>
/// The shell's motion (2.2 Ruby): the sidebar drawer (Ctrl+B), the page entrance, the palette's close. Each lands exactly where the static layout is
/// (widths 236 and 52, the page's transform the identity, opacity 1), with no clock left on any property, and all of it is instant when Windows
/// animations are off. Off-screen; no window is shown.
/// </summary>
[Collection("Wpf")]
public sealed class ShellMotionTests
{
    private static T WithShell<T>(bool animations, Func<Hosted, ShellView, ShellViewModel, UiPreferences, T> act) =>
        StaHost.Run(() =>
        {
            ThemeLoader.Reset();
            // The view models live under the UI thread's synchronization context, as in the app, so a navigation lands on the UI thread.
            SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
            using var rig = new Rig(dispatcher: WpfTestUi.Dispatcher());
            DesignData.Configure(rig.Api);
            rig.Session.Establish(new TokenResponse("a", "r", DateTime.UtcNow.AddMinutes(15), DesignData.User));
            var shell = rig.Get<ShellViewModel>();
            var view = new ShellView { DataContext = shell };
            using var host = Hosted.Create(view, 1440, 900, animations: animations);
            host.Settle(200);
            try
            {
                return act(host, view, shell, rig.Get<UiPreferences>());
            }
            finally
            {
                MotionSettings.Override = null;
            }
        });

    /// <summary>Starts <paramref name="work"/> and reads <paramref name="read"/> every few milliseconds while it runs and for <paramref name="milliseconds"/>.</summary>
    private static List<double> Sample(Hosted host, Func<Task> work, Func<double> read, int milliseconds)
    {
        var values = new List<double>();
        var task = work();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!task.IsCompleted || clock.ElapsedMilliseconds < milliseconds)
        {
            StaHost.Drain();
            host.Element.UpdateLayout();
            values.Add(read());
            Thread.Sleep(8);
            if (clock.ElapsedMilliseconds > 5000)
            {
                break;
            }
        }

        task.GetAwaiter().GetResult();
        return values;
    }

    private sealed record Drawer(bool IsRail, double Column, double Width, bool Moving, bool NavPinned, double TextOpacity, bool TextAnimated, Visibility Wordmark, double WordmarkOpacity,
        bool AnyClock, List<double> HeaderOpacities, bool Saved);

    private static Drawer Read(Hosted host, ShellView view, UiPreferences preferences)
    {
        var column = (ColumnDefinition)view.FindName("NavColumn");
        var nav = (FrameworkElement)view.FindName("Nav");
        var wordmark = (TextBlock)view.FindName("Wordmark");
        var headers = host.All<TextBlock>().Where(t => t.Name == "GroupHeader" && t.IsVisible).Select(t => t.Opacity).ToList();
        return new Drawer(view.IsRail, column.ActualWidth, column.Width.Value, view.IsDrawerMoving, !double.IsNaN(nav.Width), ShellView.GetNavTextOpacity(nav), nav.HasAnimatedProperties,
            wordmark.Visibility, wordmark.Opacity, view.HasAnimatedProperties || wordmark.HasAnimatedProperties, headers, preferences.IsNavCollapsed);
    }

    [Fact]
    public void Drawer_LandsAtExactly52And236_WithTheRailStateMatching_AndNothingLeftAnimating()
    {
        var f = WithShell(animations: true, (host, view, shell, preferences) =>
        {
            var start = Read(host, view, preferences);
            Hosted.Await(() => shell.ToggleNavCommand.ExecuteAsync());
            var started = view.IsDrawerMoving;
            host.Settle(900); // 100 ms of fade, then 260 ms of width
            var closed = Read(host, view, preferences);
            var column = (ColumnDefinition)view.FindName("NavColumn");
            var opening = Sample(host, () => shell.ToggleNavCommand.ExecuteAsync(), () => column.ActualWidth, 900);
            host.Settle(100);
            var opened = Read(host, view, preferences);

            // Ctrl+B twice in quick succession: the second press turns the move around, and it still lands exactly.
            Hosted.Await(() => shell.ToggleNavCommand.ExecuteAsync());
            host.Settle(150);
            Hosted.Await(() => shell.ToggleNavCommand.ExecuteAsync());
            host.Settle(1000);
            var reversed = Read(host, view, preferences);
            return (start, started, closed, opening, opened, reversed);
        });

        Assert.Equal(236, f.start.Column);
        Assert.False(f.start.IsRail);
        Assert.True(f.started, "Ctrl+B with animations on did not move the drawer");

        Assert.True(f.closed.IsRail);
        Assert.Equal(52, f.closed.Column);
        Assert.Equal(52, f.closed.Width);
        Assert.True(f.closed.Saved);
        Assert.Equal(Visibility.Collapsed, f.closed.Wordmark);
        Assert.Empty(f.closed.HeaderOpacities); // the rail has no group headers

        Assert.True(f.opening.Any(w => w > 53 && w < 235), $"the drawer did not widen gradually: {string.Join(", ", f.opening.Distinct())}");
        Assert.Equal(f.opening.Order().ToList(), f.opening); // it only ever widens on the way

        Assert.False(f.opened.IsRail);
        Assert.Equal(236, f.opened.Column);
        Assert.Equal(236, f.opened.Width);
        Assert.False(f.opened.Saved);
        Assert.Equal((Visibility.Visible, 1.0), (f.opened.Wordmark, f.opened.WordmarkOpacity));
        Assert.NotEmpty(f.opened.HeaderOpacities);
        Assert.All(f.opened.HeaderOpacities, o => Assert.Equal(1, o));

        Assert.Equal((false, 236.0), (f.reversed.IsRail, f.reversed.Column));
        foreach (var end in new[] { f.closed, f.opened, f.reversed })
        {
            Assert.False(end.Moving);
            Assert.False(end.NavPinned); // the sidebar's content stretches with its column again
            Assert.Equal((1.0, false), (end.TextOpacity, end.TextAnimated));
            Assert.False(end.AnyClock);
        }
    }

    [Fact]
    public void Page_FadesAndRisesIn_ThenItsTransformIsExactlyTheIdentity_AndItsOpacityOne()
    {
        var f = WithShell(animations: true, (host, view, shell, _) =>
        {
            var pageHost = host.Find<ContentControl>("PageHost");
            var title = host.Find<TextBlock>("LegacyTitle");
            var transform = (TranslateTransform)pageHost.RenderTransform;
            var focusable = true;
            var rises = Sample(host, () => shell.NavigateCommand.ExecuteAsync(shell.Items.First(i => i.Title == "Stock")), () =>
            {
                focusable &= pageHost.IsHitTestVisible && pageHost.IsEnabled; // nothing holds input back while it enters
                return transform.Y;
            }, 600);
            var entering = rises.Any(y => y > 0.5) && rises.Max() <= 10; // where it lands is read below, after the settle
            host.Settle(100);
            return (entering, rises, focusable, Identity: pageHost.RenderTransform.Value.IsIdentity, transform.Y, pageHost.Opacity, TitleOpacity: title.Opacity,
                Clocks: transform.HasAnimatedProperties || pageHost.HasAnimatedProperties || title.HasAnimatedProperties, SameTransform: ReferenceEquals(title.RenderTransform, transform));
        });

        Assert.True(f.entering, "the new page did not rise into place: " + string.Join(", ", f.rises.Distinct()));
        Assert.True(f.focusable);
        Assert.True(f.Identity);
        Assert.Equal(0, f.Y);
        Assert.Equal(1, f.Opacity);
        Assert.Equal(1, f.TitleOpacity);
        Assert.False(f.Clocks);
        Assert.True(f.SameTransform); // the shell's plain title moves with the page
    }

    [Fact]
    public void WithAnimationsOff_TheDrawerAndThePageChange_AreInstant()
    {
        var f = WithShell(animations: false, (host, view, shell, preferences) =>
        {
            Hosted.Await(() => shell.ToggleNavCommand.ExecuteAsync());
            host.Element.UpdateLayout(); // no time passes
            var closed = Read(host, view, preferences);
            var pageHost = host.Find<ContentControl>("PageHost");
            Hosted.Await(() => shell.NavigateCommand.ExecuteAsync(shell.Items.First(i => i.Title == "Donors")));
            var page = (pageHost.RenderTransform.Value.IsIdentity, pageHost.Opacity, Clocks: pageHost.HasAnimatedProperties || pageHost.RenderTransform.HasAnimatedProperties);
            Hosted.Await(() => shell.ToggleNavCommand.ExecuteAsync());
            host.Element.UpdateLayout();
            var opened = Read(host, view, preferences);
            return (closed, page, opened);
        });

        Assert.Equal((true, 52.0, false), (f.closed.IsRail, f.closed.Column, f.closed.Moving));
        Assert.Equal((false, 236.0, false), (f.opened.IsRail, f.opened.Column, f.opened.Moving));
        Assert.All(new[] { f.closed, f.opened }, d => Assert.Equal((1.0, false, false), (d.TextOpacity, d.TextAnimated, d.AnyClock)));
        Assert.Equal((true, 1.0, false), f.page);
    }

    [Fact]
    public void Palette_ClosesAtOnceForInput_ThenFadesAway_AndOpensAgainWhole()
    {
        var f = WithShell(animations: true, (host, view, shell, _) =>
        {
            var palette = (CommandPaletteView)view.FindName("Palette");
            var surface = (FrameworkElement)palette.FindName("Surface");
            var scrim = (FrameworkElement)palette.FindName("Scrim");
            shell.Palette.Open();
            host.Settle(500);
            var open = (palette.IsOpen, scrim.Opacity, surface.Opacity, Scale: surface.RenderTransform.Value.IsIdentity);
            shell.Palette.Close();
            var closing = (palette.IsOpen, palette.Visibility, palette.IsHitTestVisible);
            host.Settle(400);
            var closed = (palette.Visibility, surface.Opacity, scrim.Opacity, palette.IsHitTestVisible);
            shell.Palette.Open();
            host.Settle(500);
            var again = (palette.IsOpen, surface.Opacity, Scale: surface.RenderTransform.Value.IsIdentity, Clocks: surface.HasAnimatedProperties || scrim.HasAnimatedProperties);
            shell.Palette.Close();
            return (open, closing, closed, again);
        });

        Assert.Equal((true, 1.0, 1.0, true), f.open);
        Assert.False(f.closing.IsOpen); // closed for everything that asks, while the fade runs
        Assert.Equal(Visibility.Visible, f.closing.Visibility);
        Assert.False(f.closing.IsHitTestVisible); // the closing palette no longer takes the pointer
        Assert.Equal((Visibility.Collapsed, 1.0, 0.0, true), f.closed);
        Assert.Equal((true, 1.0, true, false), f.again);
    }
}
