using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace InterruptMonitor;

public partial class MainWindow
{
    // Runs against the real Windows counters without opening a visible window.
    private void Verify()
    {
        if (Counters.Delta(uint.MaxValue - 2, 3) != 6)
            throw new Exception("Counter wraparound");
        if (DeviceLabels.Mask(new byte[] { 0, 1 }) != 256 ||
            DeviceLabels.Mask(int.MinValue) != 1UL << 31 ||
            DeviceLabels.Mask(long.MinValue) != 1UL << 63 ||
            DeviceLabels.Mask(new byte[9]) != 0 ||
            DeviceLabels.Mask(null) != 0)
            throw new Exception("IRQ mask decoding");

        foreach (int b in new[] { 0, 2, 3, 4, 1 })
        {
            ((RadioButton)Intervals.Children[b]).IsChecked = true;
            if (!timer.IsEnabled || timer.Interval.TotalMilliseconds != interval)
                throw new Exception("Interval selection");
            Thread.Sleep(interval);
            Tick();
            if (!double.IsFinite(actual) || actual <= 0 ||
                fills.Cast<ScaleTransform>().Any(t => !double.IsFinite(t.ScaleX) || t.ScaleX < 0 || t.ScaleX > 1))
                throw new Exception("Counter scale");
        }
        Toggle();
        if (timer.IsEnabled)
            throw new Exception("Pause");
        Change(100);
        if (timer.IsEnabled)
            throw new Exception("Interval change while paused");
        Thread.Sleep(320);
        Toggle();
        if (!timer.IsEnabled || paused)
            throw new Exception("Resume");

        var frame = new DispatcherFrame();
        int calls = 0;
        var guard = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        guard.Tick += (_, _) => frame.Continue = false;
        timer.Tick += (_, _) =>
        {
            if (++calls == 5)
                frame.Continue = false;
        };
        guard.Start();
        Dispatcher.PushFrame(frame);
        timer.Stop();
        guard.Stop();
        if (calls != 5 || paused || sums[0] <= 0)
            throw new Exception("Dispatcher or counters");

        var ui = (Grid)Content;
        ui.Measure(new Size(1080, 695));
        ui.Arrange(new Rect(0, 0, 1080, 695));
        ui.UpdateLayout();
        if (Cols.ActualWidth < 900 || Cols.Children.Count != 6 || Cols.ActualHeight < 10 ||
            Table.Children.Count != sample.Count)
            throw new Exception("Unexpected layout");
    }
}
