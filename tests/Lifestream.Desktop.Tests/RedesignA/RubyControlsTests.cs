using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Lifestream.Desktop.Controls;
using Lifestream.Desktop.Theme;

namespace Lifestream.Desktop.Tests.RedesignA;

/// <summary>
/// The 2.2 "Ruby" motion and effects of the shared controls: the hover lift settles to exactly 0, every new animation is instant with animations off, and
/// the primary button's glow is a layer of its own that holds no text.
/// </summary>
[Collection("Wpf")]
public sealed class RubyControlsTests
{
    [Fact]
    public void Lift_RaisesTheCard2Dip_AndSettlesToExactlyZero_WithTheRestingShadowBack()
    {
        var f = StaHost.Run(() =>
        {
            var section = new Section { Header = "Stock by group", Content = new TextBlock { Text = "Body" } };
            Lift.SetOnHover(section, true);
            var stage = new Grid { Width = 400, Height = 300 };
            stage.Children.Add(section);
            using var host = Hosted.Create(stage, 400, 300, animations: true);
            host.Settle(100);
            var liftHost = (FrameworkElement)section.Template.FindName("PART_LiftHost", section);
            var rest = (UIElement)section.Template.FindName("PART_Shadow", section);
            var hover = (UIElement)section.Template.FindName("PART_ShadowHover", section);
            var boundsBefore = Hosted.BoundsOf(section, host.Element);

            Lift.Raise(section);
            host.Settle(400);
            var transform = Lift.TransformOf(section)!;
            var raised = (Y: transform.Y, HoverOpacity: hover.Opacity, RestOpacity: rest.Opacity, HoverVisible: hover.Visibility, OnHost: ReferenceEquals(liftHost.RenderTransform, transform));
            var boundsRaised = Hosted.BoundsOf(section, host.Element);

            Lift.Settle(section);
            host.Settle(500);
            var settled = (Y: transform.Y, Animated: transform.HasAnimatedProperties, RestOpacity: rest.Opacity, RestAnimated: rest.HasAnimatedProperties,
                HoverOpacity: hover.Opacity, HoverVisible: hover.Visibility);
            return (raised, settled, boundsBefore, boundsRaised, section.IsKeyboardFocusWithin);
        });

        Assert.True(f.raised.OnHost, "the lift moves PART_LiftHost, so the section's own hit area stays put");
        Assert.Equal(-2, f.raised.Y, 3);               // Motion.CardLift
        Assert.Equal(1, f.raised.HoverOpacity, 2);     // the hover shadow fades in...
        Assert.Equal(0, f.raised.RestOpacity, 2);      // ...over the resting one
        Assert.Equal(Visibility.Visible, f.raised.HoverVisible);
        Assert.Equal(f.boundsBefore, f.boundsRaised);  // no layout change
        Assert.Equal(0, f.settled.Y);                  // exactly 0, not 0.0001: text back on whole pixels
        Assert.False(f.settled.Animated, "no animation is left holding the transform");
        Assert.Equal(1, f.settled.RestOpacity);
        Assert.False(f.settled.RestAnimated);
        Assert.Equal(0, f.settled.HoverOpacity);
        Assert.Equal(Visibility.Collapsed, f.settled.HoverVisible);
        Assert.False(f.Item5, "the lift never moves focus");
    }

    [Fact]
    public void Lift_WithAnimationsOff_NeverMoves_AndJustSwapsTheShadows()
    {
        var f = StaHost.Run(() =>
        {
            var card = new ElevatedSurface { Level = ElevationLevel.Card, Content = new TextBlock { Text = "Card" } };
            Lift.SetOnHover(card, true);
            using var host = Hosted.Create(new Grid { Width = 300, Height = 200, Children = { card } }, 300, 200, animations: false);
            host.Settle(50);
            var hover = (UIElement)card.Template.FindName("PART_ShadowHover", card);
            var rest = (UIElement)card.Template.FindName("PART_Shadow", card);
            Lift.Raise(card);
            var up = (Transform: Lift.TransformOf(card), Hover: hover.Opacity, Resting: rest.Opacity, Visible: rest.IsVisible);
            Lift.Settle(card);
            return (up, Hover: hover.Opacity, HoverVisibility: hover.Visibility, Resting: rest.Opacity);
        });

        Assert.Null(f.up.Transform);   // nothing moves at all
        Assert.True(f.up.Visible, "a Card surface shows the resting card shadow");
        Assert.Equal(1, f.up.Hover);
        Assert.Equal(0, f.up.Resting);
        Assert.Equal(0, f.Hover);
        Assert.Equal(Visibility.Collapsed, f.HoverVisibility);
        Assert.Equal(1, f.Resting);
    }

    [Fact]
    public void EveryStoryboardInTheTheme_AndEveryCodeAnimation_IsInstant_WhenAnimationsAreOff()
    {
        var (offenders, popup, modal, toast, panelOpacity) = StaHost.Run(() =>
        {
            MotionSettings.Override = false;
            ThemeLoader.Reset();
            var found = new List<string>();
            foreach (var (key, timeline) in ThemeTimelines(ThemeLoader.Resources))
            {
                if (timeline is Storyboard or ParallelTimeline)
                {
                    continue;
                }

                // A key-frame animation with no duration of its own lasts until its last key time, so then every key time must be 0.
                var instant = timeline.Duration == Duration.Automatic && timeline is IKeyFrameAnimation frames
                    ? frames.KeyFrames.Cast<IKeyFrame>().All(k => k.KeyTime.Type == KeyTimeType.TimeSpan && k.KeyTime.TimeSpan == TimeSpan.Zero)
                    : timeline.Duration == new Duration(TimeSpan.Zero);
                if (!instant)
                {
                    found.Add($"{key}: {timeline.GetType().Name} {timeline.Duration}");
                }
            }

            using var host = Hosted.Create(new Grid { Width = 400, Height = 300 }, 400, 300, animations: false);
            var grid = (Grid)host.Element;
            var drop = new Border { Child = new TextBlock { Text = "Menu" } };
            grid.Children.Add(drop);
            var overlay = new ModalOverlay { Content = new DialogSurface { Title = "Delete donor?" } };
            grid.Children.Add(overlay);
            var view = new ToastView { DataContext = new { Message = "Saved" } };
            grid.Children.Add(view);
            host.Settle(50);
            overlay.ApplyTemplate();
            overlay.IsOpen = true;
            host.Settle(50);
            var panel = new SidePanel();
            grid.Children.Add(panel);
            host.Settle(50);
            panel.IsOpen = true;
            host.Settle(50);
            var hostPart = (UIElement)panel.Template.FindName("PART_Host", panel);
            var result = (found, PopupMotion.Play(drop).Count, overlay.PlayEntrance().Count, view.PlayEntrance().Count, (hostPart.Opacity, hostPart.HasAnimatedProperties));
            MotionSettings.Override = null;
            ThemeLoader.Reset();
            return result;
        });

        Assert.True(offenders.Count == 0, "animations that still take time with animations off: " + string.Join("; ", offenders));
        Assert.Equal(0, popup);   // the menu drop-in
        Assert.Equal(0, modal);   // the dialog grow-in and the scrim fade
        Assert.Equal(0, toast);   // the toast rise
        Assert.Equal((1.0, false), panelOpacity); // the side panel is simply there
    }

    [Fact]
    public void EveryNewAnimation_UsesItsMotionToken_WhenAnimationsAreOn()
    {
        var f = StaHost.Run(() =>
        {
            MotionSettings.Override = true;
            ThemeLoader.Reset();
            using var host = Hosted.Create(new Grid { Width = 400, Height = 300 }, 400, 300, animations: true);
            var grid = (Grid)host.Element;
            var drop = new Border { Child = new TextBlock { Text = "Menu" } };
            var overlay = new ModalOverlay { Content = new DialogSurface { Title = "Delete donor?" } };
            var view = new ToastView { DataContext = new { Message = "Saved" } };
            grid.Children.Add(drop);
            grid.Children.Add(overlay);
            grid.Children.Add(view);
            host.Settle(50);
            overlay.ApplyTemplate();
            var popup = PopupMotion.Play(drop).Select(a => a.Duration.TimeSpan.TotalMilliseconds).ToList();
            var modal = overlay.PlayEntrance().Select(a => (a.Duration.TimeSpan.TotalMilliseconds, a.FillBehavior)).ToList();
            var toast = view.PlayEntrance().Select(a => (a.Duration.TimeSpan.TotalMilliseconds, a.FillBehavior)).ToList();
            MotionSettings.Override = null;
            ThemeLoader.Reset();
            return (popup, modal, toast);
        });

        Assert.Equal([160.0, 160.0], f.popup); // Motion.Menu
        Assert.Equal(4, f.modal.Count);        // scrim fade, dialog fade, grow X and Y
        Assert.Contains(f.modal, a => a.TotalMilliseconds == 260); // Motion.Emphasized
        Assert.All(f.modal, a => Assert.Equal(FillBehavior.Stop, a.FillBehavior)); // rests on the base values: opacity 1, scale exactly 1
        Assert.Equal(2, f.toast.Count);
        Assert.All(f.toast, a => Assert.Equal((260.0, FillBehavior.Stop), a));
    }

    [Fact]
    public void PrimaryButton_Glow_IsASiblingLayerBehindTheContent_HoldsNoText_AndGoesWhenDisabled()
    {
        var f = StaHost.Run(() =>
        {
            var primary = new Button { Content = "Record donation" };
            primary.SetResourceReference(FrameworkElement.StyleProperty, "Button.Primary");
            var secondary = new Button { Content = "Cancel" };
            secondary.SetResourceReference(FrameworkElement.StyleProperty, "Button.Secondary");
            var panel = new StackPanel { Children = { primary, secondary } };
            using var host = Hosted.Create(panel, 300, 120);
            host.Settle(100);
            var glow = (FrameworkElement)primary.Template.FindName("Glow", primary);
            var content = (FrameworkElement)primary.Template.FindName("Content", primary);
            var parent = VisualTreeHelper.GetParent(glow);
            var siblings = Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(parent)).Select(i => VisualTreeHelper.GetChild(parent, i)).ToList();
            var facts = (
                Effect: glow.Effect is System.Windows.Media.Effects.DropShadowEffect,
                SameParent: ReferenceEquals(parent, VisualTreeHelper.GetParent(content)),
                Behind: siblings.IndexOf(glow) < siblings.IndexOf(content),
                Text: Hosted.Descendants(glow).OfType<TextBlock>().Count() + Hosted.Descendants(glow).OfType<ContentPresenter>().Count(),
                Visible: glow.IsVisible,
                HitTest: glow.IsHitTestVisible,
                SecondaryGlow: ((FrameworkElement)secondary.Template.FindName("Glow", secondary)).IsVisible);
            primary.IsEnabled = false;
            host.Settle(100);
            return (facts, DisabledGlow: glow.IsVisible);
        });

        Assert.True(f.facts.Effect, "the glow is a drop shadow");
        Assert.True(f.facts.SameParent, "the glow is a sibling of the content, never its ancestor");
        Assert.True(f.facts.Behind, "the glow is drawn behind the content");
        Assert.Equal(0, f.facts.Text);
        Assert.True(f.facts.Visible, "a primary button glows");
        Assert.False(f.facts.HitTest);
        Assert.False(f.facts.SecondaryGlow, "only the primary button glows");
        Assert.False(f.DisabledGlow, "a disabled primary button has no glow");
    }

    /// <summary>Every timeline of every storyboard in the theme: triggers of styles and templates, and the visual states of templates.</summary>
    private static IEnumerable<(string Key, Timeline Timeline)> ThemeTimelines(ResourceDictionary resources)
    {
        foreach (var key in AllKeys(resources))
        {
            var value = resources[key];
            var name = key.ToString() ?? "?";
            var templates = new List<FrameworkTemplate>();
            var triggers = new List<TriggerBase>();
            if (value is Style style)
            {
                for (var s = style; s is not null; s = s.BasedOn)
                {
                    triggers.AddRange(s.Triggers);
                    templates.AddRange(s.Setters.OfType<Setter>().Select(x => x.Value).OfType<FrameworkTemplate>());
                }
            }
            else if (value is FrameworkTemplate template)
            {
                templates.Add(template);
            }

            foreach (var template in templates)
            {
                if (template is ControlTemplate control)
                {
                    triggers.AddRange(control.Triggers);
                }
                else if (template is DataTemplate data)
                {
                    triggers.AddRange(data.Triggers);
                }

                if (template.LoadContent() is FrameworkElement root)
                {
                    foreach (var group in VisualStateManager.GetVisualStateGroups(root).Cast<VisualStateGroup>())
                    {
                        foreach (var board in group.States.Cast<VisualState>().Select(v => v.Storyboard).Concat(group.Transitions.Cast<VisualTransition>().Select(t => t.Storyboard)))
                        {
                            foreach (var t in Flatten(board))
                            {
                                yield return (name, t);
                            }
                        }
                    }
                }
            }

            foreach (var trigger in triggers)
            {
                var actions = trigger.EnterActions.Concat(trigger.ExitActions).Concat((trigger as EventTrigger)?.Actions ?? Enumerable.Empty<TriggerAction>());
                foreach (var board in actions.OfType<BeginStoryboard>().Select(b => b.Storyboard))
                {
                    foreach (var t in Flatten(board))
                    {
                        yield return (name, t);
                    }
                }
            }
        }
    }

    private static IEnumerable<object> AllKeys(ResourceDictionary resources) =>
        resources.Keys.Cast<object>().Concat(resources.MergedDictionaries.SelectMany(AllKeys)).Distinct();

    private static IEnumerable<Timeline> Flatten(Timeline? timeline)
    {
        if (timeline is null)
        {
            yield break;
        }

        yield return timeline;
        if (timeline is TimelineGroup group)
        {
            foreach (var child in group.Children.SelectMany(Flatten))
            {
                yield return child;
            }
        }
    }
}
