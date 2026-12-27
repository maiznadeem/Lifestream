using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Lifestream.Desktop.Theme;

namespace Lifestream.Desktop.Auth;

/// <summary>
/// The sign-in hero's "stream" (2.2): four broad, soft, translucent ribbons in the lower half of the ruby panel that drift sideways in a seamless loop.
/// Each ribbon is a thick stroke along three periods of a smooth wave, each period as wide as the panel, cached as a bitmap (<c>BitmapCache</c>) and
/// moved by its own <see cref="TranslateTransform"/> by exactly one period, so the loop has no seam and the bitmap is not redrawn while it moves. Every
/// ribbon loops in <c>Motion.Ambient</c> times its own factor, from its own phase; two drift left and two right. The loop runs only while the view is
/// loaded and visible, its window is not minimized and Windows animation effects are on (<see cref="MotionSettings.AnimationsEnabled"/>); otherwise
/// the ribbons stand still. Decoration: hidden from UI Automation and from hit testing.
/// </summary>
public sealed class HeroWaves : Canvas
{
    /// <summary>The share of the panel's height above the stream: no ribbon reaches higher, so the brand lines above it sit on the bare gradient.</summary>
    internal const double TopShare = 0.5;

    private const int Periods = 3;

    // One ribbon: its centre line and swing (shares of the panel's height), its thickness (share of the height), its brush, its loop (times
    // Motion.Ambient), its direction and its phase (share of a period). The highest reaches 0.66 - 0.05 - 0.11 / 2 = 0.555 of the height.
    private static readonly (double Centre, double Swing, double Thickness, string Brush, double Cycle, bool Left, double Phase)[] Ribbons =
    [
        (0.66, 0.05, 0.11, "Brush.HeroWave2", 1.0, true, 0.0),
        (0.75, 0.06, 0.16, "Brush.HeroWave", 1.35, false, 0.3),
        (0.85, 0.04, 0.09, "Brush.HeroWave", 0.8, true, 0.6),
        (0.94, 0.05, 0.14, "Brush.HeroWave2", 1.7, false, 0.15),
    ];

    private readonly List<(Path Path, TranslateTransform Shift)> _paths = [];
    private Window? _window;
    private Size _laidOut;

    public HeroWaves()
    {
        IsHitTestVisible = false;
        Focusable = false;
        ClipToBounds = true;
        foreach (var ribbon in Ribbons)
        {
            var shift = new TranslateTransform();
            var path = new Path
            {
                StrokeStartLineCap = PenLineCap.Flat,
                StrokeEndLineCap = PenLineCap.Flat,
                RenderTransform = shift,
                // Half resolution: the ribbons are soft translucent shapes (the upscale only softens them more), and a wide panel's three periods
                // stay within the size a graphics card takes as one texture.
                CacheMode = new BitmapCache(0.5),
                IsHitTestVisible = false,
            };
            path.SetResourceReference(Shape.StrokeProperty, ribbon.Brush);
            _paths.Add((path, shift));
            Children.Add(path);
        }

        SizeChanged += (_, _) => Restart();
        IsVisibleChanged += (_, _) => Restart();
        Loaded += (_, _) =>
        {
            _window = Window.GetWindow(this);
            if (_window is not null)
            {
                _window.StateChanged += OnWindowStateChanged;
            }

            Restart();
        };
        Unloaded += (_, _) =>
        {
            if (_window is not null)
            {
                _window.StateChanged -= OnWindowStateChanged;
                _window = null;
            }

            Stop();
        };
    }

    /// <summary>True while the ribbons drift (for tests).</summary>
    internal bool IsRunning { get; private set; }

    /// <summary>The highest point any ribbon reaches, in DIP from the top of the panel.</summary>
    internal double StreamTop => ActualHeight * TopShare;

    protected override AutomationPeer OnCreateAutomationPeer() => new DecorationPeer(this);

    private void OnWindowStateChanged(object? sender, EventArgs e) => Restart();

    /// <summary>Lays the ribbons out for the panel's size and starts the loop when every condition holds.</summary>
    private void Restart()
    {
        Stop();
        var size = new Size(ActualWidth, ActualHeight);
        if (size.Width <= 0 || size.Height <= 0)
        {
            return;
        }

        if (size != _laidOut)
        {
            _laidOut = size;
            for (var i = 0; i < Ribbons.Length; i++)
            {
                var ribbon = Ribbons[i];
                var path = _paths[i].Path;
                path.StrokeThickness = ribbon.Thickness * size.Height;
                path.Data = WaveGeometry(size.Width, ribbon.Swing * size.Height);
                SetTop(path, ribbon.Centre * size.Height);
            }
        }

        var minimized = _window?.WindowState == WindowState.Minimized;
        if (!IsLoaded || !IsVisible || minimized || !MotionSettings.AnimationsEnabled)
        {
            return;
        }

        var ambient = MotionSettings.Ambient.TimeSpan;
        for (var i = 0; i < Ribbons.Length; i++)
        {
            var ribbon = Ribbons[i];

            // One period (one panel width) per loop, starting a phase into the wave; the path is three periods wide, so the panel is always covered.
            var start = -ribbon.Phase * size.Width;
            var end = start - size.Width;
            var drift = new DoubleAnimation(ribbon.Left ? start : end, ribbon.Left ? end : start, new Duration(ambient * ribbon.Cycle)) { RepeatBehavior = RepeatBehavior.Forever };
            drift.Freeze();
            _paths[i].Shift.BeginAnimation(TranslateTransform.XProperty, drift);
        }

        IsRunning = true;
    }

    private void Stop()
    {
        foreach (var (_, shift) in _paths)
        {
            shift.BeginAnimation(TranslateTransform.XProperty, null);
        }

        IsRunning = false;
    }

    /// <summary>
    /// Three periods of a smooth wave, each <paramref name="period"/> wide, swinging <paramref name="swing"/> above and below y 0. Each half period is
    /// one cubic curve whose ends are level (both control points at the height of their end), so halves and periods, and the loop, meet without a kink.
    /// </summary>
    internal static Geometry WaveGeometry(double period, double swing)
    {
        var half = period / 2;
        var figure = new PathFigure { StartPoint = new Point(0, -swing), IsClosed = false, IsFilled = false };
        for (var i = 1; i <= 2 * Periods; i++)
        {
            var from = new Point((i - 1) * half, i % 2 == 1 ? -swing : swing);
            var to = new Point(i * half, i % 2 == 1 ? swing : -swing);
            figure.Segments.Add(new BezierSegment(new Point(from.X + (half / 2), from.Y), new Point(to.X - (half / 2), to.Y), to, true));
        }

        var geometry = new PathGeometry([figure]);
        geometry.Freeze();
        return geometry;
    }

    /// <summary>The ribbons say nothing: no control or content element, no children.</summary>
    private sealed class DecorationPeer(HeroWaves owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override bool IsControlElementCore() => false;

        protected override bool IsContentElementCore() => false;

        protected override List<AutomationPeer>? GetChildrenCore() => null;

        protected override string GetClassNameCore() => nameof(HeroWaves);
    }
}
