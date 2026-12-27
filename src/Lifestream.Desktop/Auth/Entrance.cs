using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Lifestream.Desktop.Theme;

namespace Lifestream.Desktop.Auth;

/// <summary>
/// The 2.2 staggered entrance (sign-in form, dashboard panels): each part fades in and rises <c>Motion.PageRise</c> DIP over <c>Motion.PageEnter</c>
/// with <c>Ease.Emphasized</c>, <see cref="MotionSettings.Stagger"/> after the one before it. The animations only override the parts' values while
/// they run (<see cref="FillBehavior.Stop"/>): at rest every part is back on its own opacity 1 and a translate of exactly 0, so text is crisp.
/// With Windows animation effects off nothing is animated at all. Opacity and the render transform only, never layout.
/// </summary>
internal static class Entrance
{
    /// <summary>Plays the entrance on the parts, in order. Returns false, and touches nothing, when animations are off.</summary>
    public static bool Play(FrameworkElement resources, IReadOnlyList<UIElement> parts)
    {
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentNullException.ThrowIfNull(parts);
        var duration = MotionSettings.PageEnter.TimeSpan;
        if (!MotionSettings.AnimationsEnabled || duration <= TimeSpan.Zero)
        {
            return false;
        }

        var rise = (double)resources.FindResource("Motion.PageRise");
        var ease = (IEasingFunction)resources.FindResource("Ease.Emphasized");
        for (var i = 0; i < parts.Count; i++)
        {
            var part = parts[i];
            if (part.RenderTransform is not TranslateTransform shift || shift.IsFrozen)
            {
                shift = new TranslateTransform();
                part.RenderTransform = shift;
            }

            var delay = TimeSpan.FromTicks(MotionSettings.Stagger.Ticks * i);
            part.BeginAnimation(UIElement.OpacityProperty, Delayed(0, 1, delay, duration, ease));
            shift.BeginAnimation(TranslateTransform.YProperty, Delayed(rise, 0, delay, duration, ease));
        }

        return true;
    }

    /// <summary>Stops the entrance at once: every part shows at rest.</summary>
    public static void Stop(IReadOnlyList<UIElement> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        foreach (var part in parts)
        {
            part.BeginAnimation(UIElement.OpacityProperty, null);
            (part.RenderTransform as TranslateTransform)?.BeginAnimation(TranslateTransform.YProperty, null);
        }
    }

    /// <summary>
    /// Holds <paramref name="from"/> until <paramref name="delay"/>, then eases to <paramref name="to"/> over <paramref name="duration"/>; the part
    /// waits unseen for its turn instead of showing at rest and then jumping back.
    /// </summary>
    internal static AnimationTimeline Delayed(double from, double to, TimeSpan delay, TimeSpan duration, IEasingFunction ease)
    {
        var animation = new DoubleAnimationUsingKeyFrames { Duration = delay + duration, FillBehavior = FillBehavior.Stop };
        animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(delay)));
        animation.KeyFrames.Add(new EasingDoubleKeyFrame(to, KeyTime.FromTimeSpan(delay + duration), ease));
        animation.Freeze();
        return animation;
    }
}
