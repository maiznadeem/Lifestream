using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Lifestream.Desktop.Theme;

namespace Lifestream.Desktop.Controls;

/// <summary>
/// The 2.2 entrance of a floating surface: <c>controls:PopupMotion.DropIn="True"</c> on the root of a popup's content (a menu, a context menu, a combo box
/// list, a tool tip, a flyout) fades it in and drops it <c>Motion.MenuDrop</c> (6 DIP) into place over <c>Motion.Menu</c> with <c>Ease.Decelerate</c>,
/// each time it is shown. Only its opacity and a render transform move; when the entrance ends both animations are removed, so the surface rests at
/// exactly opacity 1 and offset 0 and its text is crisp. With Windows animation effects off it just appears. The element must hold no effect of its own
/// that contains text (the shadow stays a separate layer inside it).
/// </summary>
/// <example>
/// <code>
/// &lt;Popup ...&gt;&lt;Grid controls:PopupMotion.DropIn="True"&gt;...shadow border, surface...&lt;/Grid&gt;&lt;/Popup&gt;
/// </code>
/// </example>
public static class PopupMotion
{
    public static readonly DependencyProperty DropInProperty =
        DependencyProperty.RegisterAttached("DropIn", typeof(bool), typeof(PopupMotion), new FrameworkPropertyMetadata(false, OnDropInChanged));

    private static readonly DependencyProperty DropProperty =
        DependencyProperty.RegisterAttached("Drop", typeof(TranslateTransform), typeof(PopupMotion), new FrameworkPropertyMetadata(null));

    public static bool GetDropIn(DependencyObject element) => (bool)(element ?? throw new ArgumentNullException(nameof(element))).GetValue(DropInProperty);

    public static void SetDropIn(DependencyObject element, bool value) => (element ?? throw new ArgumentNullException(nameof(element))).SetValue(DropInProperty, value);

    /// <summary>Plays the entrance (the visibility handler calls it; tests call it directly). Returns the animations it started, none when animations are off.</summary>
    internal static IReadOnlyList<AnimationTimeline> Play(UIElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (!MotionSettings.AnimationsEnabled)
        {
            Clear(element);
            return [];
        }

        var drop = element.GetValue(DropProperty) as TranslateTransform;
        if (drop is null || !ReferenceEquals(element.RenderTransform, drop))
        {
            // Made here, so it is never a frozen template copy. A surface that already moves by a transform of its own is left as it is.
            if (element.RenderTransform is not (null or MatrixTransform { Matrix.IsIdentity: true }) && !ReferenceEquals(element.RenderTransform, Transform.Identity))
            {
                return [];
            }

            drop = new TranslateTransform();
            element.RenderTransform = drop;
            element.SetValue(DropProperty, drop);
        }

        var duration = MotionSettings.Menu;
        var ease = ThemeLoader.Resources["Ease.Decelerate"] as IEasingFunction;
        var fade = new DoubleAnimation(0, 1, duration) { EasingFunction = ease, FillBehavior = FillBehavior.Stop };
        var fall = new DoubleAnimation(-ThemeTokens.Space("Motion.MenuDrop"), 0, duration) { EasingFunction = ease, FillBehavior = FillBehavior.Stop };
        element.BeginAnimation(UIElement.OpacityProperty, fade);
        drop.BeginAnimation(TranslateTransform.YProperty, fall);
        return [fade, fall];
    }

    private static void OnDropInChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement element)
        {
            return;
        }

        element.IsVisibleChanged -= OnVisibleChanged;
        if ((bool)e.NewValue)
        {
            element.IsVisibleChanged += OnVisibleChanged;
        }
    }

    private static void OnVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is UIElement element && e.NewValue is true)
        {
            Play(element);
        }
    }

    private static void Clear(UIElement element)
    {
        element.BeginAnimation(UIElement.OpacityProperty, null);
        (element.GetValue(DropProperty) as TranslateTransform)?.BeginAnimation(TranslateTransform.YProperty, null);
    }
}
