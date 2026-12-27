using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Documents;
using System.Windows.Media;

namespace Lifestream.Desktop.Controls;

/// <summary>
/// One Microsoft Fluent UI System Icon (MIT licence; Controls/IconData.cs, generated from tools/icons/fluent) drawn at <see cref="Size"/> as a filled
/// shape in <see cref="Foreground"/>, which inherits the text colour of its container. The drawing comes from the smallest Fluent grid (16, 20 or 24)
/// that is at least <see cref="Size"/>, so a 16 DIP icon is the set's own 16 px drawing, not a scaled 24. <see cref="IsFilled"/> draws the
/// filled variant instead of the regular (outline) one: the selected sidebar item and empty states. Decorative: it is hidden from UI Automation,
/// so the button or text next to it carries the name.
/// </summary>
public sealed class Icon : FrameworkElement
{
    public static readonly DependencyProperty KindProperty =
        DependencyProperty.Register(nameof(Kind), typeof(IconKind), typeof(Icon), new FrameworkPropertyMetadata(IconKind.None, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SizeProperty =
        DependencyProperty.Register(nameof(Size), typeof(double), typeof(Icon), new FrameworkPropertyMetadata(18.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner(typeof(Icon), new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsFilledProperty =
        DependencyProperty.Register(nameof(IsFilled), typeof(bool), typeof(Icon), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Ignored since 2.2 (the Fluent icons are filled shapes, not strokes); kept so existing XAML that sets it still loads.</summary>
    public static readonly DependencyProperty StrokeWidthProperty =
        DependencyProperty.Register(nameof(StrokeWidth), typeof(double), typeof(Icon), new FrameworkPropertyMetadata(1.5));

    private static readonly ConcurrentDictionary<(IconKind Kind, int Grid, bool Filled), Geometry> Cache = new();

    static Icon()
    {
        SnapsToDevicePixelsProperty.OverrideMetadata(typeof(Icon), new FrameworkPropertyMetadata(true));
        IsHitTestVisibleProperty.OverrideMetadata(typeof(Icon), new UIPropertyMetadata(false));
        FocusableProperty.OverrideMetadata(typeof(Icon), new FrameworkPropertyMetadata(false));
    }

    public IconKind Kind { get => (IconKind)GetValue(KindProperty); set => SetValue(KindProperty, value); }

    /// <summary>Edge length in DIP: 16 inside buttons, 18 in lists and the sidebar, 20 for page-level marks, 32 in empty states.</summary>
    public double Size { get => (double)GetValue(SizeProperty); set => SetValue(SizeProperty, value); }

    public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    /// <summary>Draws the Fluent filled variant instead of the regular one.</summary>
    public bool IsFilled { get => (bool)GetValue(IsFilledProperty); set => SetValue(IsFilledProperty, value); }

    /// <summary>Ignored since 2.2: the icons are filled shapes. Use <see cref="IsFilled"/> for a heavier mark.</summary>
    public double StrokeWidth { get => (double)GetValue(StrokeWidthProperty); set => SetValue(StrokeWidthProperty, value); }

    /// <summary>The frozen 24 x 24 regular geometry of an icon (for tests and for code that draws icons itself).</summary>
    public static Geometry GeometryOf(IconKind kind) => GeometryOf(kind, 24, filled: false);

    /// <summary>The frozen geometry of an icon drawn on the Fluent grid that serves <paramref name="size"/> (in that grid's units; see <see cref="GridFor"/>).</summary>
    public static Geometry GeometryOf(IconKind kind, double size, bool filled) => Load(kind, GridFor(kind, size), filled);

    /// <summary>The grid an icon of this size is drawn from: the smallest of the kind's grids (16, 20, 24) that is at least the size, else 24.</summary>
    public static int GridFor(IconKind kind, double size)
    {
        if (!IconData.All.TryGetValue(kind, out var arts))
        {
            return 24;
        }

        foreach (var art in arts)
        {
            if (art.Grid >= size)
            {
                return art.Grid;
            }
        }

        return arts[^1].Grid;
    }

    protected override Size MeasureOverride(Size availableSize) => new(Size, Size);

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        if (Kind == IconKind.None || Foreground is not { } brush)
        {
            return;
        }

        var grid = GridFor(Kind, Size);
        var geometry = Load(Kind, grid, IsFilled);
        var scale = Size / grid;
        drawingContext.PushTransform(new ScaleTransform(scale, scale));
        drawingContext.DrawGeometry(brush, null, geometry);
        drawingContext.Pop();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new IconAutomationPeer(this);

    private static Geometry Load(IconKind kind, int grid, bool filled) => Cache.GetOrAdd((kind, grid, filled), static key =>
    {
        if (!IconData.All.TryGetValue(key.Kind, out var arts) || Array.Find(arts, a => a.Grid == key.Grid) is not { Regular: not null } art)
        {
            return Geometry.Empty;
        }

        var geometry = Geometry.Parse(key.Filled ? art.Filled : art.Regular);
        geometry.Freeze();
        return geometry;
    });

    /// <summary>Icons are decoration: not in the control or content view, so screen readers skip them.</summary>
    private sealed class IconAutomationPeer(Icon owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override bool IsControlElementCore() => false;

        protected override bool IsContentElementCore() => false;

        protected override string GetClassNameCore() => nameof(Icon);
    }
}
