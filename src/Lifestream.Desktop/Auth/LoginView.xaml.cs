using System.ComponentModel;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Lifestream.Client.Auth;
using Lifestream.Desktop.Controls;
using Lifestream.Desktop.Theme;

namespace Lifestream.Desktop.Auth;

/// <summary>
/// The sign-in screen (2.2 "Ruby"). All behaviour is in LoginViewModel; this view binds to it, asks once whether the server is ready (the footer
/// pill), warns when Caps Lock is on in the password field, puts the keyboard in the username field as soon as it loads, plays the entrance once
/// (the form's parts rise in one after another and the mark pops in; nothing moves with Windows animation effects off), and lays the two sides out
/// for the window: the brand side is centred in its room and is never scaled (text stays at its own size); it sheds its caption, its overline, its
/// supporting line and then its brand row, and folds away when the matrix itself does not fit.
/// </summary>
public partial class LoginView : UserControl
{
    /// <summary>Below this width the compatibility side is hidden and the form takes the whole window.</summary>
    internal const double WideLayoutMinWidth = 900;

    private LoginViewModel? _model;

    public LoginView()
    {
        InitializeComponent();
        VersionText.Text = VersionLabel(Assembly.GetEntryAssembly() ?? typeof(LoginView).Assembly);
        DataContextChanged += (_, e) =>
        {
            if (_model is not null)
            {
                _model.PropertyChanged -= OnModelChanged;
            }

            _model = e.NewValue as LoginViewModel;
            if (_model is not null)
            {
                _model.PropertyChanged += OnModelChanged;
            }

            UpdateServerPill();
        };
    }

    /// <summary>"Lifestream 2.1.0": the three-part version of the running app.</summary>
    internal static string VersionLabel(Assembly assembly) => assembly.GetName().Version is { } v ? $"Lifestream {v.Major}.{v.Minor}.{v.Build}" : "Lifestream";

    private bool _entered;

    /// <summary>The form's parts in the order they enter.</summary>
    internal IReadOnlyList<UIElement> EntranceParts => [BrandRow, HeadingBlock, FieldsBlock, SignInPart, DemoBlock, Footer];

    /// <summary>True while the entrance runs (for tests).</summary>
    internal bool IsEntering { get; private set; }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_model is { Server: ServerReadiness.Checking })
        {
            _ = _model.CheckServerAsync();
        }

        // Focus first, never after the entrance: a person can type their username the moment the window appears.
        UsernameBox.Focus();
        SetCaptionOnHero(Hero.Visibility == Visibility.Visible);
        if (!_entered)
        {
            _entered = true;
            PlayEntrance();
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        StopEntrance();
        SetCaptionOnHero(false);
    }

    /// <summary>The window's caption buttons sit over the hero while it shows: they draw in OnHero then, and in Ink again once it folds or this view goes.</summary>
    private void SetCaptionOnHero(bool onHero)
    {
        if (Window.GetWindow(this) is Chrome.ChromeWindow window)
        {
            window.CaptionOnHero = onHero;
        }
    }

    /// <summary>
    /// The form's parts fade in and rise one after another (Motion.PageEnter, MotionSettings.Stagger apart, Ease.Emphasized), and the mark fades in
    /// and scales up from 0.9 with Ease.Pop over Motion.Emphasized. The animations hold no value at rest: when they end, every part is at opacity 1
    /// and a translate of 0, the mark at scale 1.
    /// </summary>
    private void PlayEntrance()
    {
        if (!Entrance.Play(this, EntranceParts))
        {
            return;
        }

        IsEntering = true;
        var pop = MotionSettings.Emphasized.TimeSpan;
        var ease = (IEasingFunction)FindResource("Ease.Pop");
        var delay = TimeSpan.FromTicks(MotionSettings.Stagger.Ticks * 2);
        HeroMark.BeginAnimation(OpacityProperty, Entrance.Delayed(0, 1, delay, pop, ease));
        var scale = Entrance.Delayed(LogoEntranceScale, 1, delay, pop, ease);
        HeroMarkScale.BeginAnimation(ScaleTransform.ScaleXProperty, scale);
        HeroMarkScale.BeginAnimation(ScaleTransform.ScaleYProperty, scale);

        // One timer, stopped when it fires or when the view unloads: it only clears IsEntering.
        var last = TimeSpan.FromTicks(MotionSettings.Stagger.Ticks * (EntranceParts.Count - 1)) + MotionSettings.PageEnter.TimeSpan;
        _entranceDone = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher) { Interval = last > delay + pop ? last : delay + pop };
        _entranceDone.Tick += (_, _) => StopEntrance();
        _entranceDone.Start();
    }

    /// <summary>The mark's scale when it starts to pop in.</summary>
    private const double LogoEntranceScale = 0.9;

    private DispatcherTimer? _entranceDone;

    private void StopEntrance()
    {
        Entrance.Stop(EntranceParts);
        HeroMark.BeginAnimation(OpacityProperty, null);
        HeroMarkScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        HeroMarkScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        _entranceDone?.Stop();
        _entranceDone = null;
        IsEntering = false;
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LoginViewModel.Server))
        {
            UpdateServerPill();
        }
    }

    private void UpdateServerPill() => ServerPill.Kind = _model?.Server switch
    {
        ServerReadiness.Ready => BadgeKind.Success,
        ServerReadiness.Waking => BadgeKind.Info,
        ServerReadiness.Unreachable => BadgeKind.Critical,
        _ => BadgeKind.Neutral,
    };

    private void OnPasswordKey(object sender, KeyEventArgs e) => UpdateCapsLock();

    private void OnPasswordFocus(object sender, KeyboardFocusChangedEventArgs e) => UpdateCapsLock();

    private void UpdateCapsLock() =>
        CapsLockWarning.Visibility = PasswordBox.IsKeyboardFocusWithin && Keyboard.IsKeyToggled(Key.CapsLock) ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>The width of the form side beside the matrix: 560, or 440 in a compact window (below 1280) so the matrix keeps its size.</summary>
    private const double FormWidth = 560;
    private const double CompactFormWidth = 440;

    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => ApplyLayout(e.NewSize);

    /// <summary>Lays out the form and the compatibility side for a view of this size.</summary>
    private void ApplyLayout(Size size)
    {
        var compact = size.Width < Responsive.StandardWidth;
        var formWidth = compact ? CompactFormWidth : FormWidth;
        var margin = HeroContent.Margin;
        var room = new Size(Math.Max(0, size.Width - formWidth - margin.Left - margin.Right), Math.Max(0, size.Height - margin.Top - margin.Bottom));

        // The whole brand side when there is room; in a shorter window without its caption, then its overline, then the supporting line, then the
        // brand row (the mark and the brand line); not at all when the matrix would not fit. Each piece is measured at its real size: nothing is scaled.
        var wide = size.Width >= WideLayoutMinWidth;
        if (wide)
        {
            UIElement[] folds = [HeroCaption, HeroOverline, HeroSupport, HeroBrand];
            foreach (var piece in folds)
            {
                piece.Visibility = Visibility.Visible;
            }

            wide = HeroFits(room);
            foreach (var piece in folds)
            {
                if (wide)
                {
                    break;
                }

                piece.Visibility = Visibility.Collapsed;
                wide = HeroFits(room);
            }
        }

        Hero.Visibility = wide ? Visibility.Visible : Visibility.Collapsed;
        SetCaptionOnHero(wide && IsLoaded);
        HeroColumn.Width = wide ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        FormColumn.Width = wide ? new GridLength(formWidth) : new GridLength(1, GridUnitType.Star);
        FormSide.BorderThickness = wide ? ThemeTokens.Inset("Inset.R1") : new Thickness(0);
        Form.Margin = ThemeTokens.Inset(wide && compact ? "Inset.L40T40R40B32" : "Inset.L72T48R72B40");
    }

    /// <summary>True when the explanation, as it is now, fits the room at its natural size.</summary>
    private bool HeroFits(Size room)
    {
        HeroBlock.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return HeroBlock.DesiredSize.Width <= room.Width && HeroBlock.DesiredSize.Height <= room.Height;
    }
}
