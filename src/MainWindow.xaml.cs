using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
namespace InterruptMonitor;

public partial class MainWindow : Window
{
    readonly Counters sample = new();
    readonly DispatcherTimer timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(100) };
    readonly double[] scale = { 1000, 500, 1000 }, floor = { 1000, 500, 1000 };
    readonly double[] sums = new double[3], top = new double[3];
    static SolidColorBrush ColorOf(string hex)
    {
        var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        b.Freeze();
        return b;
    }
    static readonly SolidColorBrush[] colors = { ColorOf("#67CDFE"), ColorOf("#61DFC3"), ColorOf("#C5AEFF") };
    static readonly Brush faint = ColorOf("#9BACC3"), bright = ColorOf("#ECF1FA"), rail = ColorOf("#2B3444"), pair = ColorOf("#161D29");
    static readonly CultureInfo de = CultureInfo.GetCultureInfo("de-DE");
    static string Format(double value) => value.ToString("N0", de);
    readonly TextBlock[] totals;
    readonly TextBlock[,] cells;
    readonly ScaleTransform[,] fills;
    int interval = 100;
    bool paused;
    double actual;
    static void Add(Grid g, UIElement child, int n)
    {
        Grid.SetColumn(child, n);
        g.Children.Add(child);
    }
    static TextBlock Text(string text, Brush br, int size = 13, bool strong = false)
    {
        var t = new TextBlock
        {
            Text = text,
            Foreground = br,
            FontSize = size,
            FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        t.Typography.NumeralAlignment = FontNumeralAlignment.Tabular;
        return t;
    }
    static void Layout(Grid g)
    {
        foreach (var w in new[] { 52, 75, 0, 0, 0, 137 })
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = w == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(w) });
    }
    public MainWindow()
    {
        InitializeComponent();
        totals = new[] { Total0, Total1, Total2 };
        MaxHeight = SystemParameters.WorkArea.Height;
        MaxWidth = SystemParameters.WorkArea.Width;
        var labels = DeviceLabels.Read(sample.Count);
        cells = new TextBlock[sample.Count, 3];
        fills = new ScaleTransform[sample.Count, 3];
        Layout(Cols);
        string[] names = { "CPU", "Kern", "Interrupts / s", "DPCs / s", "Threadwechsel / s", "IRQ-Ziel (gesetzt)" };
        for (int i = 0; i < names.Length; i++)
        {
            var h = Text(names[i], i >= 2 && i <= 4 ? colors[i - 2] : faint, 12, true);
            if (i == 0)
                h.Margin = new Thickness(9, 0, 0, 0);
            Add(Cols, h, i);
        }
        for (int i = 0; i < sample.Count; i++)
        {
            var g = new Grid { Height = 30, Background = sample.CoreGroup[i] % 2 == 0 ? pair : Brushes.Transparent };
            Layout(g);
            var cpu = Text(i.ToString(), bright, 13, true);
            cpu.Margin = new Thickness(10, 0, 0, 0);
            Add(g, cpu, 0);
            Add(g, Text(sample.Core[i], faint, 12), 1);
            for (int j = 0; j < 3; j++)
            {
                var block = new Grid { Margin = new Thickness(0, 0, 18, 0) };
                block.ColumnDefinitions.Add(new ColumnDefinition());
                block.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(59) });
                var bg = new Border { Background = rail, Height = 7, CornerRadius = new CornerRadius(3) };
                fills[i, j] = new ScaleTransform(0, 1);
                bg.Child = new Border { Background = colors[j], CornerRadius = new CornerRadius(3), RenderTransform = fills[i, j] };
                Add(block, bg, 0);
                var value = Text("–", bright);
                value.HorizontalAlignment = HorizontalAlignment.Right;
                cells[i, j] = value;
                Add(block, value, 1);
                Add(g, block, j + 2);
            }
            var label = Text(labels[i], colors[1], 12, true);
            if (labels[i].Length > 0)
                label.ToolTip = labels[i];
            Add(g, label, 5);
            Table.Children.Add(g);
        }
        Scroll.ScrollChanged += (_, _) => Cols.Margin = new Thickness(0, 1, Scroll.ComputedVerticalScrollBarVisibility == Visibility.Visible ? SystemParameters.VerticalScrollBarWidth : 0, 6);
        OnTop.Checked += (_, _) => Topmost = true;
        OnTop.Unchecked += (_, _) => Topmost = false;
        PauseButton.Click += (_, _) => Toggle();
        foreach (RadioButton b in Intervals.Children)
            b.Checked += (_, _) => Change(int.Parse((string)b.Tag));
        timer.Tick += (_, _) => { try { Tick(); } catch (Exception ex) { timer.Stop(); paused = true; PauseButton.Content = "Weiter"; StatusLine.Text = ex.Message; } };
        Loaded += (_, _) => { if (!paused && !timer.IsEnabled) StartSample(); };
        Closed += (_, _) => timer.Stop();
    }
    void StartSample()
    {
        try
        {
            sample.Reset();
            timer.Start();
            StatusLine.Text = "Live  ·  " + interval + " ms";
        }
        catch (Exception ex) { timer.Stop(); paused = true; PauseButton.Content = "Weiter"; StatusLine.Text = ex.Message; }
    }
    void Change(int ms)
    {
        timer.Stop();
        interval = ms;
        timer.Interval = TimeSpan.FromMilliseconds(ms);
        floor.CopyTo(scale, 0);
        if (!paused)
            StartSample();
    }
    void Toggle()
    {
        paused = !paused;
        PauseButton.Content = paused ? "Weiter" : "Pause";
        if (paused)
        {
            timer.Stop();
            StatusLine.Text = "Pausiert  ·  letzte Messung " + DateTime.Now.ToString("HH:mm:ss");
        }
        else
            StartSample();
    }
    void Tick()
    {
        actual = sample.Read();
        RenderSample();
    }
    void RenderSample()
    {
        Array.Clear(sums);
        Array.Clear(top);
        for (int i = 0; i < sample.Count; i++)
            for (int j = 0; j < 3; j++)
            {
                var v = sample.Rates[i, j];
                sums[j] += v;
                top[j] = Math.Max(top[j], v);
            }
        double decay = Math.Pow(0.65, actual);
        for (int j = 0; j < 3; j++)
        {
            scale[j] = Math.Max(Math.Max(floor[j], scale[j] * decay), top[j]);
            totals[j].Text = Format(sums[j]);
            for (int i = 0; i < sample.Count; i++)
            {
                double v = sample.Rates[i, j];
                fills[i, j].ScaleX = v / scale[j];
                var str = Format(v);
                var cell = cells[i, j];
                if (cell.Text != str)
                    cell.Text = str;
                var col = v == top[j] && v > 0 ? colors[j] : bright;
                if (cell.Foreground != col)
                    cell.Foreground = col;
            }
        }
        StatusLine.Text = "Live  ·  Messfenster " + Format(actual * 1000) + " ms";
    }
    [STAThread]
    public static int Main(string[] args)
    {
        bool test = args is ["--test"];
        try
        {
            var app = new Application();
            var view = new MainWindow();
            if (test)
            {
                view.Verify();
                return 0;
            }
            return app.Run(view);
        }
        catch (Exception ex)
        {
            if (test)
                Console.Error.WriteLine(ex);
            else
                MessageBox.Show(ex.Message, "Interrupt-Monitor", MessageBoxButton.OK, MessageBoxImage.Warning);
            return 1;
        }
    }
}
