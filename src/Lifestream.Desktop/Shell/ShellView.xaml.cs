using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Lifestream.Client.Shell;
using Lifestream.Desktop.Chrome;
using Lifestream.Desktop.Controls;
using Lifestream.Desktop.Theme;

namespace Lifestream.Desktop.Shell;

/// <summary>
/// The main window's content (direction A): the title bar (mark, search field that opens the palette, the bell with its notifications flyout, account),
/// the sidebar (full, or an icon rail when collapsed with Ctrl+B or when the window is compact), the page on the canvas, toasts and the command palette. It adapts to
/// the window's breakpoint (Controls/Responsive): below 1280 DIP the sidebar is a rail, the title bar is 40 DIP and the search collapses to a button.
/// F6 moves focus between the regions: title bar, sidebar, page.
/// <para>
/// Motion (2.2): Ctrl+B opens and closes the sidebar as a drawer. Closing, the labels, group headers, account text and wordmark fade out
/// (<c>Motion.Fast</c>), then the column narrows to the rail (<c>Motion.Emphasized</c>, <c>Ease.Emphasized</c>); opening, the column widens first and
/// the text fades in after. The sidebar's content is laid out at its final width for the whole move, so nothing reflows while the column changes; only
/// the page's edge and the title search slide. A new page fades in and rises <c>Motion.PageRise</c> over <c>Motion.PageEnter</c>. The bell's dot pulses
/// once when the count goes up. All of it is instant when Windows animations are off, and the drawer is instant when the window crosses the Compact
/// breakpoint; nothing waits on an animation before taking focus or input.
/// </para>
/// </summary>
public partial class ShellView : UserControl
{
    /// <summary>The space kept free at the right of the title bar for the window's caption buttons.</summary>
    public static readonly GridLength CaptionButtonsColumn = new(ChromeWindow.CaptionButtonsWidth);

    public static readonly DependencyProperty IsRailProperty =
        DependencyProperty.Register(nameof(IsRail), typeof(bool), typeof(ShellView), new FrameworkPropertyMetadata(false));

    /// <summary>
    /// The opacity of the sidebar's words (item labels and counts, group headers, the account's name), inherited from <c>Nav</c>: the drawer fades
    /// it out before the sidebar narrows and in after it widens. 1 at rest.
    /// </summary>
    public static readonly DependencyProperty NavTextOpacityProperty =
        DependencyProperty.RegisterAttached("NavTextOpacity", typeof(double), typeof(ShellView), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.Inherits));

    /// <summary>The sidebar column's width in DIP (236 full, 52 rail); the drawer animates it.</summary>
    private static readonly DependencyProperty NavWidthProperty =
        DependencyProperty.Register(nameof(NavWidth), typeof(double), typeof(ShellView), new PropertyMetadata(0.0, (d, e) => ((ShellView)d).NavColumn.Width = new GridLength((double)e.NewValue)));

    private static readonly DependencyPropertyDescriptor BreakpointDescriptor = DependencyPropertyDescriptor.FromProperty(Responsive.BreakpointProperty, typeof(Grid));

    private readonly ShellMotion _motion = new();
    private ShellViewModel? _model;
    private NotificationsViewModel? _notifications;
    private int _notificationCount;

    /// <summary>Counts page entrances: one held for layout that a newer page overtook does not start.</summary>
    private int _pageEntry;

    /// <summary>Counts drawer moves: a step of an earlier move that lands after a newer one started does nothing.</summary>
    private int _drawerMove;

    public ShellView()
    {
        InitializeComponent();
        Notifications.Anchor = NotificationsButton;
        BreakpointDescriptor.AddValueChanged(Root, OnBreakpointChanged);
        DataContextChanged += OnDataContextChanged;
        PageHost.LayoutUpdated += (_, _) => UpdateLegacyTitle();
        PreviewKeyDown += OnPreviewKeyDown;
        Nav.AddHandler(System.Windows.Controls.Primitives.ToggleButton.CheckedEvent, new RoutedEventHandler(OnNavItemChecked));
        Nav.AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, new RoutedEventHandler(OnNavItemClicked));
        Unloaded += (_, _) => BreakpointDescriptor.RemoveValueChanged(Root, OnBreakpointChanged);
        CloseAccountMenuWithItsItems();
        Apply();
    }

    /// <summary>True while the sidebar shows as the 52 DIP icon rail.</summary>
    public bool IsRail { get => (bool)GetValue(IsRailProperty); private set => SetValue(IsRailProperty, value); }

    /// <summary>True while the drawer is moving (for tests: the end state is read after it lands).</summary>
    public bool IsDrawerMoving { get; private set; }

    private double NavWidth { get => (double)GetValue(NavWidthProperty); set => SetValue(NavWidthProperty, value); }

    public static double GetNavTextOpacity(DependencyObject element) => (double)element.GetValue(NavTextOpacityProperty);

    public static void SetNavTextOpacity(DependencyObject element, double value) => element.SetValue(NavTextOpacityProperty, value);

    /// <summary>The current breakpoint of the shell (for tests).</summary>
    public Breakpoint Breakpoint => Responsive.GetBreakpoint(Root);

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_model is not null)
        {
            _model.PropertyChanged -= OnModelChanged;
        }

        if (_notifications is not null)
        {
            _notifications.PropertyChanged -= OnNotificationsChanged;
        }

        _model = e.NewValue as ShellViewModel;
        _notifications = _model?.Notifications;
        if (_model is not null)
        {
            _model.PropertyChanged += OnModelChanged;
        }

        if (_notifications is not null)
        {
            _notifications.PropertyChanged += OnNotificationsChanged;
            _notificationCount = _notifications.Count;
        }

        Apply();
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!Dispatcher.CheckAccess())
        {
            _ = Dispatcher.BeginInvoke(() => OnModelChanged(sender, e));
            return;
        }

        if (e.PropertyName is nameof(ShellViewModel.IsNavCollapsed))
        {
            Apply(animate: true);
        }
        else if (e.PropertyName is nameof(ShellViewModel.CurrentPage))
        {
            EnterPage();
        }
    }

    private void OnBreakpointChanged(object? sender, EventArgs e) => Apply();

    /// <summary>
    /// Lays the shell out for the breakpoint and the person's sidebar choice. A change of that choice (Ctrl+B, the account menu) moves the drawer when
    /// animations are on and the window is not Compact; everything else (the first layout, crossing the breakpoint) is instant and stops a move in flight.
    /// </summary>
    private void Apply(bool animate = false)
    {
        var compact = Responsive.GetBreakpoint(Root) == Breakpoint.Compact;
        var rail = compact || _model?.IsNavCollapsed == true;
        if (animate && !compact && rail != IsRail && IsLoaded && MotionSettings.AnimationsEnabled)
        {
            MoveDrawer(rail);
            return;
        }

        _drawerMove++;
        IsDrawerMoving = false;
        _motion.Stop(this, NavWidthProperty);
        _motion.Stop(Nav, NavTextOpacityProperty);
        _motion.Stop(Wordmark, OpacityProperty);
        Nav.ClearValue(NavTextOpacityProperty);
        Wordmark.Opacity = 1;
        Lay(rail, compact);
        Nav.Width = double.NaN;
        Nav.HorizontalAlignment = HorizontalAlignment.Stretch;
        NavWidth = SidebarWidth(rail);
    }

    private static double SidebarWidth(bool rail) => ThemeTokens.Space(rail ? "Width.Rail" : "Width.Sidebar");

    /// <summary>
    /// The drawer. Closing: the words fade out, then the column narrows. Opening: the column widens, then the words fade in. The sidebar's content is
    /// pinned at its final width (left-aligned) for the move, so its items never reflow; the column's end width is exact when it lands.
    /// </summary>
    private void MoveDrawer(bool toRail)
    {
        var move = ++_drawerMove;
        IsDrawerMoving = true;
        var fast = MotionSettings.Fast;
        var emphasized = MotionSettings.Emphasized;
        var ease = ShellMotion.Ease("Ease.Emphasized");

        void Resize(Action landed)
        {
            Lay(toRail, compact: false);
            Nav.HorizontalAlignment = HorizontalAlignment.Left;
            Nav.Width = SidebarWidth(toRail) - Nav.Margin.Left - Nav.Margin.Right;
            _motion.To(this, NavWidthProperty, SidebarWidth(toRail), emphasized, ease, done: () =>
            {
                if (move == _drawerMove)
                {
                    Nav.Width = double.NaN;
                    Nav.HorizontalAlignment = HorizontalAlignment.Stretch;
                    landed();
                }
            });
        }

        void Landed()
        {
            if (move == _drawerMove)
            {
                Nav.ClearValue(NavTextOpacityProperty);
                IsDrawerMoving = false;
            }
        }

        if (toRail)
        {
            _motion.To(Wordmark, OpacityProperty, 0, fast);
            _motion.To(Nav, NavTextOpacityProperty, 0, fast, done: () =>
            {
                if (move == _drawerMove)
                {
                    Resize(() =>
                    {
                        Wordmark.Opacity = 1; // collapsed over a rail in a wide window; whole again for when it shows
                        Landed();
                    });
                }
            });
        }
        else
        {
            _motion.To(Nav, NavTextOpacityProperty, 0, new Duration(TimeSpan.Zero));
            _motion.To(Wordmark, OpacityProperty, 0, new Duration(TimeSpan.Zero));
            Resize(() =>
            {
                _motion.To(Wordmark, OpacityProperty, 1, fast);
                _motion.To(Nav, NavTextOpacityProperty, 1, fast, done: Landed);
            });
        }
    }

    /// <summary>Lays out everything but the sidebar column's width for the rail or the full sidebar, and for a Compact window or not.</summary>
    private void Lay(bool rail, bool compact)
    {
        IsRail = rail;
        Nav.Margin = IsRail ? ThemeTokens.Inset("Inset.T6B12") : ThemeTokens.Inset("Inset.L8T6R8B12");
        AccountText.Visibility = IsRail ? Visibility.Collapsed : Visibility.Visible;
        AccountButton.HorizontalAlignment = IsRail ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
        AccountButton.Padding = IsRail ? ThemeTokens.Inset("Pad.4") : ThemeTokens.Inset("Inset.H12V10");
        // Beside the full sidebar and in a compact window the name follows the mark. Over a rail in a wider window (Ctrl+B) the search field starts where the
        // name would be, so the mark stands alone.
        Wordmark.Visibility = IsRail && !compact ? Visibility.Collapsed : Visibility.Visible;

        var titleHeight = ThemeTokens.Space(compact ? "Height.TitleBarCompact" : "Height.TitleBar");
        TitleRow.Height = new GridLength(titleHeight);
        if (Window.GetWindow(this) is ChromeWindow window)
        {
            window.TitleBarHeight = titleHeight;
        }

        SearchField.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        CompactSearch.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
        // The bell stays at every width: it is the only way to what needs attention from a screen other than the dashboard.
        AvatarButton.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        ApplyPageMargin();
        LegacyTitle.Margin = compact ? ThemeTokens.Inset("Inset.L22T18R16") : ThemeTokens.Inset("Inset.L32T24R32");
    }

    /// <summary>
    /// A new page fades in and rises <c>Motion.PageRise</c> into place over <c>Motion.PageEnter</c> (<c>Ease.Emphasized</c>); the shell's plain title moves
    /// with it (it shares the transform). There is no exit animation: the old page is gone at once, and focus and input go to the new one without waiting.
    /// The page is held at the start (transparent, lowered) until it is laid out and the entrance starts then: building a screen can take longer than
    /// the entrance, which would otherwise run out unseen. Lands at exactly opacity 1 and offset 0; nothing at all when animations are off.
    /// </summary>
    private void EnterPage()
    {
        var entry = ++_pageEntry;
        _motion.Stop(PageRise, TranslateTransform.YProperty);
        _motion.Stop(PageHost, OpacityProperty);
        _motion.Stop(LegacyTitle, OpacityProperty);
        var duration = MotionSettings.PageEnter;
        if (!IsLoaded || duration.TimeSpan <= TimeSpan.Zero)
        {
            Rest();
            return;
        }

        var rise = ThemeTokens.Space("Motion.PageRise");
        PageRise.Y = rise;
        PageHost.Opacity = 0;
        LegacyTitle.Opacity = 0;
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (entry != _pageEntry)
            {
                return; // a newer page took over
            }

            if (!IsLoaded)
            {
                Rest();
                return;
            }

            var ease = ShellMotion.Ease("Ease.Emphasized");
            _motion.To(PageRise, TranslateTransform.YProperty, 0, duration, ease, from: rise);
            _motion.To(PageHost, OpacityProperty, 1, duration, ease, from: 0);
            _motion.To(LegacyTitle, OpacityProperty, 1, duration, ease, from: 0);
        });

        void Rest()
        {
            PageRise.Y = 0;
            PageHost.Opacity = 1;
            LegacyTitle.Opacity = 1;
        }
    }

    /// <summary>The bell's dot grows and settles once when the number of things that need attention goes up (no loop; nothing when animations are off).</summary>
    private void OnNotificationsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(NotificationsViewModel.Count) || _notifications is null)
        {
            return;
        }

        if (!Dispatcher.CheckAccess())
        {
            _ = Dispatcher.BeginInvoke(() => OnNotificationsChanged(sender, e));
            return;
        }

        var count = _notifications.Count;
        var rose = count > _notificationCount;
        _notificationCount = count;
        if (rose)
        {
            // After the shell's own update of HasNotifications (posted), so the dot is visible when it pulses.
            _ = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, PulseBell);
        }
    }

    private void PulseBell()
    {
        var duration = MotionSettings.Standard;
        if (!IsLoaded || !BellDot.IsVisible || duration.TimeSpan <= TimeSpan.Zero)
        {
            return;
        }

        var ease = ShellMotion.Ease("Ease.Decelerate");
        var peak = ThemeTokens.Space("Motion.PulseScale");
        foreach (var axis in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
        {
            var pulse = new DoubleAnimation(1, peak, duration) { EasingFunction = ease, AutoReverse = true };
            pulse.Completed += (_, _) => BellPulse.BeginAnimation(axis, null);
            BellPulse.BeginAnimation(axis, pulse);
        }
    }

    /// <summary>A page that draws its own page header (the direction A PageHeader) hides the shell's plain title.</summary>
    private void UpdateLegacyTitle()
    {
        var owns = FindPage() is { } page && ShellPage.GetOwnsHeader(page);
        var visibility = owns ? Visibility.Collapsed : Visibility.Visible;
        if (LegacyTitle.Visibility != visibility)
        {
            LegacyTitle.Visibility = visibility;
            ApplyPageMargin();
        }
    }

    /// <summary>The page's inset: 32 at the sides (22/16 compact); 24 from the top for a page with its own header, 20 under the shell's title.</summary>
    private void ApplyPageMargin() =>
        PageHost.Margin = ThemeTokens.Inset(Breakpoint == Breakpoint.Compact ? "Inset.L22T18R16B16" : LegacyTitle.Visibility == Visibility.Collapsed ? "Inset.L32T24R32B24" : "Inset.L32T20R32B24");

    private FrameworkElement? FindPage() =>
        VisualTreeHelper.GetChildrenCount(PageHost) > 0 && VisualTreeHelper.GetChild(PageHost, 0) is ContentPresenter presenter && VisualTreeHelper.GetChildrenCount(presenter) > 0
            ? VisualTreeHelper.GetChild(presenter, 0) as FrameworkElement
            : null;

    /// <summary>The account menu opens on click and on Enter or Space (the buttons are focusable), so it is reachable by keyboard.</summary>
    /// <summary>
    /// The account menu closes when one of its items runs, however it was run: a mouse click closes it on its own, but an item invoked through UI
    /// Automation (a screen reader's way) left it open, and after "Sign out" its popup stayed over the sign-in window and the next session's
    /// main window (night-iso's isolated real-app walk). It also closes with the shell, whatever closes the window while it is open.
    /// </summary>
    private void CloseAccountMenuWithItsItems()
    {
        if (Resources["AccountMenu"] is ContextMenu menu)
        {
            menu.AddHandler(MenuItem.ClickEvent, new RoutedEventHandler((_, _) => menu.IsOpen = false));
            Unloaded += (_, _) => menu.IsOpen = false;
        }
    }

    private void OnAccountClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && Resources["AccountMenu"] is ContextMenu menu)
        {
            menu.PlacementTarget = button;
            menu.Placement = button == AvatarButton ? System.Windows.Controls.Primitives.PlacementMode.Bottom : System.Windows.Controls.Primitives.PlacementMode.Top;
            menu.IsOpen = true;
        }
    }

    private NavItem? _clickedItem;

    /// <summary>A click (pointer, Space or Enter) runs the item's command itself; remembered so <see cref="OnNavItemChecked"/> does not navigate a second time.</summary>
    private void OnNavItemClicked(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is RadioButton { DataContext: NavItem item })
        {
            _clickedItem = item;
            _ = Dispatcher.BeginInvoke(DispatcherPriority.Background, () => _clickedItem = null);
        }
    }

    /// <summary>
    /// A sidebar item selected without a click navigates too. UI Automation's Select (a screen reader's or a voice-control tool's way to choose a radio
    /// button) only checks the button and raises no click, so without this the item looked chosen while the page stayed where it was.
    /// </summary>
    private void OnNavItemChecked(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not RadioButton { DataContext: NavItem item } button || item.IsSelected)
        {
            return;
        }

        _ = Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            if (!ReferenceEquals(_clickedItem, item) && button.IsChecked == true && !item.IsSelected && _model?.NavigateCommand.CanExecute(item) == true)
            {
                _model.NavigateCommand.Execute(item);
            }
        });
    }

    /// <summary>F6 and Shift+F6 cycle the regions: title bar, sidebar, page (and the palette's own field while it is open).</summary>
    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && Notifications.IsOpen)
        {
            // Esc closes the notifications wherever the focus is (in the flyout, or still on the bell).
            _model?.Notifications.Close();
            e.Handled = true;
            return;
        }

        if (e.Key != Key.F6 || Palette.IsOpen || Notifications.IsOpen)
        {
            return;
        }

        var regions = new FrameworkElement[] { SearchField.IsVisible ? SearchField : CompactSearch, Nav, PageHost };
        var current = Array.FindIndex(regions, r => r.IsKeyboardFocusWithin);
        var step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? -1 : 1;
        for (var i = 1; i <= regions.Length; i++)
        {
            var next = regions[((current < 0 ? (step > 0 ? -1 : 0) : current) + (step * i) + (regions.Length * 2)) % regions.Length];
            if (FocusRegion(next))
            {
                e.Handled = true;
                return;
            }
        }
    }

    private bool FocusRegion(FrameworkElement region)
    {
        if (region.Focusable && region.IsVisible)
        {
            return region.Focus();
        }

        if (region == Nav)
        {
            var selected = FindVisual<RadioButton>(Nav, r => r.IsChecked == true) ?? FindVisual<RadioButton>(Nav, _ => true);
            return selected?.Focus() == true;
        }

        _ = Dispatcher.BeginInvoke(DispatcherPriority.Input, () => region.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)));
        return region.IsVisible;
    }

    private static T? FindVisual<T>(DependencyObject root, Func<T, bool> match)
        where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T found && match(found))
            {
                return found;
            }

            if (FindVisual(child, match) is { } deeper)
            {
                return deeper;
            }
        }

        return null;
    }
}
