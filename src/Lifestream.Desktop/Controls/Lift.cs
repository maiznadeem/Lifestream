using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Lifestream.Desktop.Theme;

namespace Lifestream.Desktop.Controls;

/// <summary>
/// The 2.2 hover lift of a card: <c>controls:Lift.OnHover="True"</c> raises the element <c>Motion.CardLift</c> (2 DIP) while the pointer is over it and
/// cross-fades its resting card shadow to the hover shadow (<c>Elevation.Card.*</c> to <c>Elevation.CardHover.*</c>), then settles back when the pointer
/// leaves, over <c>Motion.Standard</c> with <c>Ease.Decelerate</c>. Only a render transform and opacities change: no layout, no focus, no automation.
/// When it has settled the transform is exactly 0 (the animation is removed), so text is drawn on whole pixels. With Windows animation effects off the
/// shadows swap at once and nothing moves.
/// <para>
/// What moves: the template part <c>PART_LiftHost</c> of a control that has one (<see cref="Section"/>, an <see cref="ElevatedSurface"/> of level Card),
/// else the element itself. A control whose root stays put keeps a still hit area, so a pointer on the card's bottom edge does not make it bob. The
/// shadows: the template parts <c>PART_Shadow</c> (rest) and <c>PART_ShadowHover</c> (hover, collapsed until a lift begins), or the elements set with
/// <see cref="ShadowProperty"/> and <see cref="HoverShadowProperty"/>; an element with neither just lifts.
/// </para>
/// </summary>
/// <example>
/// <code>
/// &lt;controls:Section Header="Stock by group" controls:Lift.OnHover="True"&gt;...&lt;/controls:Section&gt;
/// &lt;controls:ElevatedSurface Level="Card" controls:Lift.OnHover="True"&gt;...&lt;/controls:ElevatedSurface&gt;
/// </code>
/// </example>
public static class Lift
{
    public static readonly DependencyProperty OnHoverProperty =
        DependencyProperty.RegisterAttached("OnHover", typeof(bool), typeof(Lift), new FrameworkPropertyMetadata(false, OnOnHoverChanged));

    /// <summary>The resting shadow layer of an element without a <c>PART_Shadow</c> template part (optional).</summary>
    public static readonly DependencyProperty ShadowProperty =
        DependencyProperty.RegisterAttached("Shadow", typeof(UIElement), typeof(Lift), new FrameworkPropertyMetadata(null));

    /// <summary>The hover shadow layer of an element without a <c>PART_ShadowHover</c> template part (optional).</summary>
    public static readonly DependencyProperty HoverShadowProperty =
        DependencyProperty.RegisterAttached("HoverShadow", typeof(UIElement), typeof(Lift), new FrameworkPropertyMetadata(null));

    private static readonly DependencyProperty StateProperty =
        DependencyProperty.RegisterAttached("State", typeof(LiftState), typeof(Lift), new FrameworkPropertyMetadata(null));

    public static bool GetOnHover(DependencyObject element) => (bool)(element ?? throw new ArgumentNullException(nameof(element))).GetValue(OnHoverProperty);

    public static void SetOnHover(DependencyObject element, bool value) => (element ?? throw new ArgumentNullException(nameof(element))).SetValue(OnHoverProperty, value);

    public static UIElement? GetShadow(DependencyObject element) => (UIElement?)(element ?? throw new ArgumentNullException(nameof(element))).GetValue(ShadowProperty);

    public static void SetShadow(DependencyObject element, UIElement? value) => (element ?? throw new ArgumentNullException(nameof(element))).SetValue(ShadowProperty, value);

    public static UIElement? GetHoverShadow(DependencyObject element) => (UIElement?)(element ?? throw new ArgumentNullException(nameof(element))).GetValue(HoverShadowProperty);

    public static void SetHoverShadow(DependencyObject element, UIElement? value) => (element ?? throw new ArgumentNullException(nameof(element))).SetValue(HoverShadowProperty, value);

    /// <summary>The transform that lifts <paramref name="element"/> (null until the first lift). For tests.</summary>
    internal static TranslateTransform? TransformOf(FrameworkElement element) => (element.GetValue(StateProperty) as LiftState)?.Transform;

    /// <summary>Raises the element as the pointer would (tests call it; the pointer handlers call it).</summary>
    internal static void Raise(FrameworkElement element) => (element.GetValue(StateProperty) as LiftState)?.Go(true);

    /// <summary>Settles the element back as when the pointer leaves.</summary>
    internal static void Settle(FrameworkElement element) => (element.GetValue(StateProperty) as LiftState)?.Go(false);

    private static void OnOnHoverChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element)
        {
            return;
        }

        if (element.GetValue(StateProperty) is LiftState old)
        {
            old.Detach();
            element.ClearValue(StateProperty);
        }

        if ((bool)e.NewValue)
        {
            element.SetValue(StateProperty, new LiftState(element));
        }
    }

    private sealed class LiftState
    {
        private readonly FrameworkElement _owner;
        private int _version;

        public LiftState(FrameworkElement owner)
        {
            _owner = owner;
            owner.MouseEnter += OnEnter;
            owner.MouseLeave += OnLeave;
        }

        public TranslateTransform? Transform { get; private set; }

        public void Detach()
        {
            _owner.MouseEnter -= OnEnter;
            _owner.MouseLeave -= OnLeave;
            Go(false);
        }

        private void OnEnter(object sender, System.Windows.Input.MouseEventArgs e) => Go(true);

        private void OnLeave(object sender, System.Windows.Input.MouseEventArgs e) => Go(false);

        public void Go(bool up)
        {
            var version = ++_version;
            var (rest, hover) = Shadows();
            var animate = MotionSettings.AnimationsEnabled;
            var duration = MotionSettings.Standard;
            var ease = ThemeLoader.Resources["Ease.Decelerate"] as IEasingFunction;
            if (up && hover is not null)
            {
                hover.Visibility = Visibility.Visible;
            }

            if (up && animate)
            {
                var transform = EnsureTransform();
                transform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-ThemeTokens.Space("Motion.CardLift"), duration) { EasingFunction = ease });
            }

            if (!animate)
            {
                Transform?.BeginAnimation(TranslateTransform.YProperty, null);
                rest?.BeginAnimation(UIElement.OpacityProperty, null);
                hover?.BeginAnimation(UIElement.OpacityProperty, null);
                if (rest is not null)
                {
                    rest.Opacity = up ? 0 : 1;
                }

                if (hover is not null)
                {
                    hover.Opacity = up ? 1 : 0;
                    hover.Visibility = up ? Visibility.Visible : Visibility.Collapsed;
                }

                return;
            }

            rest?.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(up ? 0 : 1, duration) { EasingFunction = ease });
            hover?.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(up ? 1 : 0, duration) { EasingFunction = ease });
            if (up || Transform is not { } lifted)
            {
                if (!up)
                {
                    Finish(version, rest, hover);
                }

                return;
            }

            var settle = new DoubleAnimation(0, duration) { EasingFunction = ease };
            settle.Completed += (_, _) => Finish(version, rest, hover);
            lifted.BeginAnimation(TranslateTransform.YProperty, settle);
        }

        /// <summary>After settling: the animations go, so the transform is exactly 0 and the shadows are at their base values; the hover shadow is collapsed.</summary>
        private void Finish(int version, UIElement? rest, UIElement? hover)
        {
            if (version != _version)
            {
                return;
            }

            Transform?.BeginAnimation(TranslateTransform.YProperty, null);
            if (Transform is not null)
            {
                Transform.Y = 0;
            }

            rest?.BeginAnimation(UIElement.OpacityProperty, null);
            hover?.BeginAnimation(UIElement.OpacityProperty, null);
            if (rest is not null)
            {
                rest.Opacity = 1;
            }

            if (hover is not null)
            {
                hover.Opacity = 0;
                hover.Visibility = Visibility.Collapsed;
            }
        }

        private FrameworkElement Target() => (_owner as Control)?.Template?.FindName("PART_LiftHost", _owner) as FrameworkElement ?? _owner;

        private (UIElement? Resting, UIElement? Hovered) Shadows()
        {
            var template = (_owner as Control)?.Template;
            var rest = template?.FindName("PART_Shadow", _owner) as UIElement ?? GetShadow(_owner);
            var hover = template?.FindName("PART_ShadowHover", _owner) as UIElement ?? GetHoverShadow(_owner);

            // A surface that is not resting as a card (an ElevatedSurface of another level hides PART_Shadow) keeps its own shadow: it just lifts.
            return rest is { Visibility: not Visibility.Visible } ? (null, null) : (rest, hover);
        }

        /// <summary>
        /// The lift transform on the target, made here (never a frozen template copy). An existing transform of the target is kept: the lift is added after it.
        /// </summary>
        private TranslateTransform EnsureTransform()
        {
            var target = Target();
            if (Transform is not null && IsOn(target, Transform))
            {
                return Transform;
            }

            var lift = new TranslateTransform();
            var current = target.RenderTransform;
            if (current is null || ReferenceEquals(current, System.Windows.Media.Transform.Identity) || current is MatrixTransform { Matrix.IsIdentity: true })
            {
                target.RenderTransform = lift;
            }
            else
            {
                var group = new TransformGroup();
                group.Children.Add(current.IsFrozen ? current.Clone() : current);
                group.Children.Add(lift);
                target.RenderTransform = group;
            }

            Transform = lift;
            return lift;
        }

        private static bool IsOn(UIElement target, TranslateTransform lift) =>
            ReferenceEquals(target.RenderTransform, lift) || (target.RenderTransform is TransformGroup g && g.Children.Contains(lift));
    }
}
