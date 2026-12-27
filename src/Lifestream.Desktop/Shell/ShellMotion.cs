using System.Windows;
using System.Windows.Media.Animation;
using Lifestream.Desktop.Theme;

namespace Lifestream.Desktop.Shell;

/// <summary>
/// The shell's code-driven animations (the drawer, the page entrance, the palette and the flyout). Each animated property has one slot: a new animation
/// replaces the one running there and starts from where it is, and when an animation lands its clock is removed and the property keeps the exact end
/// value as its own (a translate at 0, a scale and an opacity at 1), so text at rest is never left on a fractional offset. A zero duration (Windows
/// "Animation effects" off) sets the end value at once and runs <c>done</c> before returning.
/// </summary>
internal sealed class ShellMotion
{
    private readonly Dictionary<(IAnimatable Target, DependencyProperty Property), AnimationClock> _clocks = [];

    /// <summary>An easing token of the theme (<c>Ease.Emphasized</c>, <c>Ease.Decelerate</c>...).</summary>
    public static IEasingFunction Ease(string key) =>
        ThemeLoader.Resources[key] as IEasingFunction ?? throw new InvalidOperationException($"Theme token '{key}' is missing or is not an easing function.");

    /// <summary>True while an animation of this slot is running.</summary>
    public bool IsRunning(IAnimatable target, DependencyProperty property) => _clocks.ContainsKey((target, property));

    /// <summary>Animates <paramref name="property"/> to <paramref name="to"/> (from <paramref name="from"/>, or from where it is now), then runs <paramref name="done"/>.</summary>
    public void To(IAnimatable target, DependencyProperty property, double to, Duration duration, IEasingFunction? ease = null, double? from = null, Action? done = null)
    {
        var element = (DependencyObject)target;
        var start = from ?? (double)element.GetValue(property);
        element.SetValue(property, to); // the end state is the property's own value: removing the clock leaves it exact
        if (duration.TimeSpan <= TimeSpan.Zero || start.Equals(to) && from is null && !IsRunning(target, property))
        {
            Stop(target, property);
            done?.Invoke();
            return;
        }

        var clock = new DoubleAnimation(start, to, duration) { EasingFunction = ease }.CreateClock();
        _clocks[(target, property)] = clock;
        clock.Completed += (_, _) =>
        {
            if (_clocks.TryGetValue((target, property), out var current) && ReferenceEquals(current, clock))
            {
                Stop(target, property);
                done?.Invoke();
            }
        };
        target.ApplyAnimationClock(property, clock, HandoffBehavior.SnapshotAndReplace);
    }

    /// <summary>Removes the slot's animation; the property shows its own value again.</summary>
    public void Stop(IAnimatable target, DependencyProperty property)
    {
        _clocks.Remove((target, property));
        target.ApplyAnimationClock(property, null);
    }
}
