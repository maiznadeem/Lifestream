using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using Lifestream.Client.Shell;
using Lifestream.Desktop.Theme;

namespace Lifestream.Desktop.Shell;

/// <summary>
/// The command palette (Ctrl+K): a 640 DIP flyout under the title bar with a query field and grouped results. Up and Down move through the results
/// (the field keeps focus), Enter runs the selected one, Esc or a click outside closes it and focus goes back where it was. It opens with the scrim
/// fading in and the palette fading and scaling up from <c>Motion.DialogScaleFrom</c> (<c>Motion.Standard</c>, <c>Ease.Emphasized</c>), and closes with a
/// quick fade (<c>Motion.Fast</c>). Focus moves at once both ways: the field takes it as the palette opens, and it goes back as soon as it closes, while the
/// fade still runs (the closing palette no longer takes the pointer and is not <see cref="IsOpen"/>). None of it when Windows animations are off.
/// </summary>
public partial class CommandPaletteView : UserControl
{
    /// <summary>The height of the fade over the bottom of the results while more rows are below (<c>MoreBelow</c> in the list's template).</summary>
    internal const double FadeHeight = 28;

    private readonly ShellMotion _motion = new();
    private CommandPaletteViewModel? _model;
    private IInputElement? _returnFocus;
    private bool _closing;

    public CommandPaletteView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    /// <summary>True while the palette is shown (not while its closing fade runs).</summary>
    public bool IsOpen => Visibility == Visibility.Visible && !_closing;

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_model is not null)
        {
            _model.PropertyChanged -= OnModelChanged;
        }

        _model = e.NewValue as CommandPaletteViewModel;
        if (_model is not null)
        {
            _model.PropertyChanged += OnModelChanged;
        }
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CommandPaletteViewModel.IsOpen))
        {
            if (_model!.IsOpen)
            {
                Show();
            }
            else
            {
                Hide();
            }
        }
        else if (e.PropertyName == nameof(CommandPaletteViewModel.SelectedIndex))
        {
            KeepSelectionInView();
        }
    }

    private ScrollViewer? ResultsScroll => Results.Template?.FindName("Scroll", Results) as ScrollViewer;

    /// <summary>True while the results have rows below their viewport.</summary>
    internal static bool HasMoreBelow(ScrollViewer scroll) => scroll.VerticalOffset + scroll.ViewportHeight < scroll.ExtentHeight - 0.5;

    /// <summary>
    /// Brings the row Up, Down, Page Up or Page Down moved to into view, clear of the fade while more rows are below it, so it is never cut off or
    /// faded. It goes by the model's row: the list's own selection may not have followed the model yet when this runs. The first row scrolls to the
    /// top, with its group's heading.
    /// </summary>
    private void KeepSelectionInView()
    {
        if (_model is null || ResultsScroll is not { } scroll || _model.SelectedIndex < 0 || _model.SelectedIndex >= _model.Items.Count)
        {
            return;
        }

        if (_model.SelectedIndex == 0)
        {
            scroll.ScrollToTop();
            return;
        }

        var item = _model.Items[_model.SelectedIndex];
        Results.ScrollIntoView(item);
        Results.UpdateLayout();
        if (Results.ItemContainerGenerator.ContainerFromItem(item) is not FrameworkElement row || !row.IsVisible)
        {
            return;
        }

        var bottom = row.TransformToAncestor(scroll).TransformBounds(new Rect(row.RenderSize)).Bottom;
        var clear = scroll.Padding.Top + scroll.ViewportHeight - FadeHeight;
        if (HasMoreBelow(scroll) && bottom > clear)
        {
            scroll.ScrollToVerticalOffset(scroll.VerticalOffset + bottom - clear);
        }
    }

    /// <summary>Shows the fade over the last visible rows while there are more below, and hides it at the end of the list.</summary>
    private void OnResultsScrolled(object sender, ScrollChangedEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, sender) && sender is ScrollViewer scroll && Results.Template.FindName("MoreBelow", Results) is UIElement fade)
        {
            fade.Visibility = HasMoreBelow(scroll) ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void Show()
    {
        if (!_closing)
        {
            _returnFocus = Keyboard.FocusedElement; // reopened while closing: focus still goes back where it was before the first opening
        }

        _closing = false;
        IsHitTestVisible = true;
        Visibility = Visibility.Visible;
        Hint.Visibility = Visibility.Visible;
        var duration = MotionSettings.Standard;
        var ease = ShellMotion.Ease("Ease.Emphasized");
        var from = ThemeTokens.Space("Motion.DialogScaleFrom");
        Surface.RenderTransformOrigin = new Point(0.5, 0);
        _motion.To(Scrim, OpacityProperty, 1, duration, from: Scrim.Opacity);
        _motion.To(Surface, OpacityProperty, 1, duration, ease, from: _motion.IsRunning(Surface, OpacityProperty) ? Surface.Opacity : 0);
        _motion.To(OpenScale, System.Windows.Media.ScaleTransform.ScaleXProperty, 1, duration, ease, from: from);
        _motion.To(OpenScale, System.Windows.Media.ScaleTransform.ScaleYProperty, 1, duration, ease, from: from);
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            QueryBox.Focus();
            Keyboard.Focus(QueryBox);
        });
    }

    private void Hide()
    {
        var hadFocus = IsKeyboardFocusWithin;
        var duration = MotionSettings.Fast;
        if (duration.TimeSpan > TimeSpan.Zero && IsLoaded)
        {
            _closing = true;
            IsHitTestVisible = false;
            _motion.To(Scrim, OpacityProperty, 0, duration);
            _motion.To(Surface, OpacityProperty, 0, duration, ShellMotion.Ease("Ease.Accelerate"), done: () =>
            {
                if (_closing)
                {
                    Collapse();
                }
            });
        }
        else
        {
            Collapse();
        }

        if (_returnFocus is UIElement { IsVisible: true } element)
        {
            element.Focus();
        }
        else if (hadFocus)
        {
            Keyboard.ClearFocus(); // never leave the keyboard in a palette that is going away
        }

        _returnFocus = null;
    }

    /// <summary>Takes the palette away and leaves it at rest (scrim clear, surface whole, scale 1) for the next opening.</summary>
    private void Collapse()
    {
        _closing = false;
        IsHitTestVisible = true;
        Visibility = Visibility.Collapsed;
        _motion.To(Scrim, OpacityProperty, 0, new Duration(TimeSpan.Zero));
        _motion.To(Surface, OpacityProperty, 1, new Duration(TimeSpan.Zero));
        _motion.To(OpenScale, System.Windows.Media.ScaleTransform.ScaleXProperty, 1, new Duration(TimeSpan.Zero));
        _motion.To(OpenScale, System.Windows.Media.ScaleTransform.ScaleYProperty, 1, new Duration(TimeSpan.Zero));
    }

    private void OnQueryChanged(object sender, TextChangedEventArgs e) => Hint.Visibility = QueryBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

    private void OnQueryKeyDown(object sender, KeyEventArgs e)
    {
        if (_model is null)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Down:
                _model.Move(1);
                e.Handled = true;
                break;
            case Key.Up:
                _model.Move(-1);
                e.Handled = true;
                break;
            case Key.PageDown:
                _model.Move(5);
                e.Handled = true;
                break;
            case Key.PageUp:
                _model.Move(-5);
                e.Handled = true;
                break;
            case Key.Enter:
                _ = _model.RunSelectedAsync();
                e.Handled = true;
                break;
            case Key.Escape:
                _model.Close();
                e.Handled = true;
                break;
        }
    }

    private void OnResultClick(object sender, MouseButtonEventArgs e)
    {
        if (_model is not null && (e.OriginalSource as DependencyObject)?.FindAncestor<ListBoxItem>() is { DataContext: PaletteItem item })
        {
            _ = _model.RunAsync(item);
        }
    }

    private void OnLayerMouseDown(object sender, MouseButtonEventArgs e) => _model?.Close();

    private void OnSurfaceMouseDown(object sender, MouseButtonEventArgs e) => e.Handled = true;
}

/// <summary>"Ctrl+D" to the keys ["Ctrl", "D"], for the shortcut keycaps in the palette.</summary>
public sealed class ShortcutKeysConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is string { Length: > 0 } text ? text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : Array.Empty<string>();

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Visual-tree helpers.</summary>
internal static class VisualTreeExtensions
{
    public static T? FindAncestor<T>(this DependencyObject element)
        where T : DependencyObject
    {
        for (var current = element; current is not null; current = System.Windows.Media.VisualTreeHelper.GetParent(current))
        {
            if (current is T found)
            {
                return found;
            }
        }

        return null;
    }
}
