using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace FitGirlLauncher.Views;

public partial class GameDetailView : UserControl
{
    public GameDetailView()
    {
        InitializeComponent();
    }

    /// <summary>
    /// A plain mouse wheel does nothing on a horizontal-only ScrollViewer, so the
    /// screenshot strip couldn't be scrolled without dragging the scrollbar. Turn the
    /// wheel into sideways scrolling while there's more strip to see; at either end
    /// the wheel goes back to scrolling the page.
    /// </summary>
    private void ScreenshotStrip_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is not ScrollViewer strip)
            return;
        e.Handled = true;
        var atStart = strip.HorizontalOffset <= 0 && e.Delta > 0;
        var atEnd = strip.HorizontalOffset >= strip.ScrollableWidth && e.Delta < 0;
        if (strip.ScrollableWidth > 0 && !atStart && !atEnd)
        {
            strip.ScrollToHorizontalOffset(strip.HorizontalOffset - e.Delta);
            return;
        }
        // Nothing left to scroll sideways — hand the wheel to the page's ScrollViewer
        // (the strip's own ScrollViewer would otherwise swallow it).
        if (strip.Parent is UIElement parent)
        {
            parent.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
            {
                RoutedEvent = UIElement.MouseWheelEvent,
                Source = strip
            });
        }
    }
}
