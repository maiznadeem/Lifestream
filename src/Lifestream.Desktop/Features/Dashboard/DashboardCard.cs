using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Lifestream.Desktop.Theme;

namespace Lifestream.Desktop.Features.Dashboard;

/// <summary>
/// The 2.2 card look of a dashboard panel: the panel sits on an ambient shadow (<c>Elevation.Card.*</c>, in <c>Color.CardShadow</c>) drawn by a
/// separate, empty <see cref="Border"/> behind it, never by an effect on the panel (its text stays ClearType). On hover the card rises
/// <c>Motion.CardLift</c> DIP and a deeper shadow (<c>Elevation.CardHover.*</c>) fades in, over <c>Motion.Standard</c> with <c>Ease.Decelerate</c>;
/// leaving puts it back at exactly 0. The template is in DashboardView.xaml (template parts <c>Lift</c> and <c>HoverShadow</c>). The card is not
/// a stop and has no automation peer of its own: the panel inside it is what screen readers meet.
/// </summary>
public sealed class DashboardCard : ContentControl
{
    private TranslateTransform? _lift;
    private UIElement? _hoverShadow;

    public DashboardCard()
    {
        Focusable = false;
        IsTabStop = false;
    }

    /// <summary>True while the card is raised (the pointer is over it).</summary>
    internal bool IsLifted { get; private set; }

    /// <summary>How far the card is raised now (for tests): 0 at rest, <c>Motion.CardLift</c> when hovered and settled.</summary>
    internal double LiftOffset => -(_lift?.Y ?? 0);

    /// <summary>The opacity of the deeper hover shadow now (for tests).</summary>
    internal double HoverShadowOpacity => _hoverShadow?.Opacity ?? 0;

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _lift = null;
        if (GetTemplateChild("Lift") is UIElement lift)
        {
            _lift = new TranslateTransform();
            lift.RenderTransform = _lift;
        }

        _hoverShadow = GetTemplateChild("HoverShadow") as UIElement;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => null!;

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        SetLifted(true);
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        SetLifted(false);
    }

    /// <summary>Raises the card or lets it back down (the hover; tests call it, since they send no pointer input).</summary>
    internal void SetLifted(bool lifted)
    {
        IsLifted = lifted;
        if (_lift is null || _hoverShadow is null)
        {
            return;
        }

        var duration = MotionSettings.Standard;
        var ease = (IEasingFunction)FindResource("Ease.Decelerate");
        var rise = lifted ? -(double)FindResource("Motion.CardLift") : 0;
        _lift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(rise, duration) { EasingFunction = ease });
        _hoverShadow.BeginAnimation(OpacityProperty, new DoubleAnimation(lifted ? 1 : 0, duration) { EasingFunction = ease });
    }
}
