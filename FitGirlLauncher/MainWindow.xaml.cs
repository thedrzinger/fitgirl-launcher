using System.Windows;
using System.Windows.Input;
using FitGirlLauncher.ViewModels;

namespace FitGirlLauncher;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;

    public MainWindow()
    {
        InitializeComponent();
        _viewModel = new MainViewModel();
        DataContext = _viewModel;
        SettingsPane.DataContext = _viewModel;
    }

    /// <summary>Esc closes the screenshot popup, else goes back to the library from a
    /// game page (or clears the search). ←/→ page through screenshots in the popup.</summary>
    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_viewModel.ScreenshotViewer is { } viewer)
        {
            switch (e.Key)
            {
                case Key.Left:
                    viewer.Step(-1);
                    e.Handled = true;
                    return;
                case Key.Right:
                case Key.Space:
                    viewer.Step(+1);
                    e.Handled = true;
                    return;
            }
        }
        if (e.Key == Key.Escape && _viewModel.GoBack())
            e.Handled = true;
    }

    /// <summary>Clicking the dimmed area around the screenshot closes the popup.</summary>
    private void ViewerBackdrop_Click(object sender, MouseButtonEventArgs e) =>
        _viewModel.ScreenshotViewer = null;

    /// <summary>The mouse's "back" side button does the same as Esc.</summary>
    private void Window_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.XButton1 && _viewModel.GoBack())
            e.Handled = true;
    }

    // ── Custom title bar ──

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Maximize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    /// <summary>
    /// A maximized custom-chrome window extends past the screen by the resize-frame
    /// width on every side; pad the content by that much so nothing is cut off.
    /// Also swaps the maximize/restore glyph.
    /// </summary>
    private void Window_StateChanged(object? sender, EventArgs e)
    {
        var maximized = WindowState == WindowState.Maximized;
        RootBorder.Margin = maximized ? SystemParameters.WindowResizeBorderThickness : new Thickness(0);
        MaxButton.Content = maximized ? "" : "";
        MaxButton.ToolTip = maximized ? "Restore" : "Maximize";
    }
}
