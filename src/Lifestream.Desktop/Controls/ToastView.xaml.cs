using System.Collections;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Lifestream.Client.Common;
using Lifestream.Desktop.Theme;

namespace Lifestream.Desktop.Controls;

/// <summary>
/// One toast (SHELL-30): the kind sets the icon and accent from tokens; hovering or focusing it pauses its countdown; its message
/// is a polite live region, so a screen reader announces it when it appears. It rises <c>Motion.ToastRise</c> (12) and fades in over
/// <c>Motion.Emphasized</c> (<c>Ease.Emphasized</c>) the first time it is shown, and <see cref="PlayExit"/> fades it and slides it back down.
/// </summary>
public partial class ToastView : UserControl
{
    private readonly TranslateTransform _rise = new();
    private bool _entered;

    public ToastView()
    {
        InitializeComponent();
        PART_Motion.RenderTransform = _rise;
        DataContextChanged += (_, _) => ApplyKind();
        Loaded += (_, _) =>
        {
            ApplyKind();
            if (!_entered)
            {
                _entered = true;
                PlayEntrance();
            }

            UIElementAutomationPeer.CreatePeerForElement(MessageText)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        };
        MouseEnter += (_, _) => Item?.Pause();
        MouseLeave += (_, _) => ResumeIfIdle();
        IsKeyboardFocusWithinChanged += (_, e) =>
        {
            if ((bool)e.NewValue)
            {
                Item?.Pause();
            }
            else
            {
                ResumeIfIdle();
            }
        };
    }

    private ToastItem? Item => DataContext as ToastItem;

    /// <summary>
    /// The entrance: up from <c>Motion.ToastRise</c> below and from transparent. Both animations stop on their base values (offset 0, opacity 1), so a shown
    /// toast rests on whole pixels. Returns the animations it started (none with animations off). Tests call it.
    /// </summary>
    internal IReadOnlyList<AnimationTimeline> PlayEntrance()
    {
        if (!MotionSettings.AnimationsEnabled)
        {
            PART_Motion.BeginAnimation(OpacityProperty, null);
            _rise.BeginAnimation(TranslateTransform.YProperty, null);
            return [];
        }

        var ease = ThemeLoader.Resources["Ease.Emphasized"] as IEasingFunction;
        var fade = new DoubleAnimation(0, 1, MotionSettings.Emphasized) { EasingFunction = ease, FillBehavior = FillBehavior.Stop };
        var rise = new DoubleAnimation(ThemeTokens.Space("Motion.ToastRise"), 0, MotionSettings.Emphasized) { EasingFunction = ease, FillBehavior = FillBehavior.Stop };
        PART_Motion.BeginAnimation(OpacityProperty, fade);
        _rise.BeginAnimation(TranslateTransform.YProperty, rise);
        return [fade, rise];
    }

    /// <summary>
    /// The exit: fades out and slides down <c>Motion.ToastRise</c> over <c>Motion.Standard</c> (<c>Ease.Accelerate</c>), then runs <paramref name="done"/>.
    /// With animations off <paramref name="done"/> runs at once. The leaving toast takes no pointer input.
    /// </summary>
    internal void PlayExit(Action done)
    {
        ArgumentNullException.ThrowIfNull(done);
        IsHitTestVisible = false;
        if (!MotionSettings.AnimationsEnabled)
        {
            done();
            return;
        }

        var ease = ThemeLoader.Resources["Ease.Accelerate"] as IEasingFunction;
        var fade = new DoubleAnimation(0, MotionSettings.Standard) { EasingFunction = ease };
        fade.Completed += (_, _) => done();
        _rise.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(ThemeTokens.Space("Motion.ToastRise"), MotionSettings.Standard) { EasingFunction = ease });
        PART_Motion.BeginAnimation(OpacityProperty, fade);
    }

    private void ResumeIfIdle()
    {
        if (!IsMouseOver && !IsKeyboardFocusWithin)
        {
            Item?.Resume();
        }
    }

    private void ApplyKind()
    {
        if (Item is null)
        {
            return;
        }

        var (kind, brushKey) = Item.Kind switch
        {
            ToastKind.Success => (IconKind.Checkc, "Brush.Success"),
            ToastKind.Warning => (IconKind.Alert, "Brush.Warning"),
            ToastKind.Error => (IconKind.Alert, "Brush.Critical"),
            _ => (IconKind.Info, "Brush.Info"),
        };
        Icon.Kind = kind;
        if (TryFindResource(brushKey) is System.Windows.Media.Brush brush)
        {
            Icon.Foreground = brush;
        }

        AutomationProperties.SetName(this, $"{Item.Kind} notification");
    }
}

/// <summary>
/// The bottom-right stack of toasts. Bind its DataContext to the toast service and its ItemsSource to the service's toasts. The toasts are drawn in a
/// stack of its own that follows the items: a new item gets a <see cref="ToastView"/> (which rises in), and a removed item's view plays its exit and
/// then leaves, so a dismissed toast fades and slides out instead of vanishing.
/// </summary>
public sealed class ToastHost : ItemsControl
{
    private static readonly ControlTemplate StackTemplate = CreateTemplate();
    private readonly List<(object Item, ToastView View)> _shown = [];
    private StackPanel? _stack;

    public ToastHost()
    {
        Template = StackTemplate;
        Focusable = false;
        HorizontalAlignment = HorizontalAlignment.Right;
        VerticalAlignment = VerticalAlignment.Bottom;
        Margin = Theme.ThemeTokens.Inset("Inset.R24B24");
        AutomationProperties.SetName(this, "Notifications");
        AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Polite);
        ((INotifyCollectionChanged)Items).CollectionChanged += (_, e) =>
        {
            Sync();
            if (e.Action == NotifyCollectionChangedAction.Add)
            {
                UIElementAutomationPeer.CreatePeerForElement(this)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            }
        };
    }

    /// <inheritdoc />
    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _stack?.Children.Clear();
        _stack = GetTemplateChild("PART_Stack") as StackPanel;
        if (_stack is not null)
        {
            foreach (var (_, view) in _shown)
            {
                _stack.Children.Add(view);
            }
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    private static ControlTemplate CreateTemplate()
    {
        var template = new ControlTemplate(typeof(ToastHost)) { VisualTree = new FrameworkElementFactory(typeof(StackPanel), "PART_Stack") };
        template.Seal();
        return template;
    }

    /// <summary>Brings the stack in line with the items: views for new items (in item order), the exit for views whose item went.</summary>
    private void Sync()
    {
        var items = ((IEnumerable)Items).Cast<object>().ToList();
        foreach (var (item, view) in _shown.ToList())
        {
            if (!items.Contains(item) && view.IsHitTestVisible)
            {
                view.PlayExit(() => Forget(view));
            }
        }

        var position = 0;
        foreach (var item in items)
        {
            var index = _shown.FindIndex(s => ReferenceEquals(s.Item, item) && s.View.IsHitTestVisible);
            if (index < 0)
            {
                var view = new ToastView { DataContext = item };
                index = Math.Min(position, _shown.Count);
                _shown.Insert(index, (item, view));
                _stack?.Children.Insert(index, view);
            }

            position = index + 1;
        }
    }

    private void Forget(ToastView view)
    {
        var index = _shown.FindIndex(s => ReferenceEquals(s.View, view));
        if (index >= 0)
        {
            _shown.RemoveAt(index);
        }

        _stack?.Children.Remove(view);
    }
}
