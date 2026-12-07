using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Threading;

namespace SAM_UI_Avalonia.Fx;

/// <summary>
/// Overall system CPU use (all programs, all cores) for the status bar: a scrolling copper
/// history graph with the current percentage beside it. Sampled twice a second via
/// GetSystemTimes; the graph glides between samples. Keeps running when ANiMATED EFFECTS is off
/// (it's a monitor, not decoration), but does nothing while the window is minimised.
/// </summary>
public sealed class CpuMeter : Control
{
    private const int History = 48;          // samples shown (24 s)
    private const int TicksPerSample = 6;    // 6 x 80 ms = ~0.5 s
    private const double TextWidth = 42;

    private readonly double[] _hist = new double[History];
    private readonly DispatcherTimer _timer;
    private int _tick;
    private double _shown;                   // smoothed value for the number
    private long _lastIdle, _lastTotal;
    private bool _primed;

    public CpuMeter()
    {
        IsHitTestVisible = true;
        ToolTip.SetTip(this, "CPU use of the whole PC (all programs, all cores)");
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(80), DispatcherPriority.Background, (_, _) => Step());
        Skin.Changed += InvalidateVisual;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (!OperatingSystem.IsWindows()) { IsVisible = false; return; }
        Sample();
        _timer.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _timer.Stop();
    }

    private void Step()
    {
        if (TopLevel.GetTopLevel(this) is Window { WindowState: WindowState.Minimized }) return;
        if (++_tick >= TicksPerSample)
        {
            _tick = 0;
            double v = Sample();
            if (v >= 0)
            {
                Array.Copy(_hist, 1, _hist, 0, History - 1);
                _hist[History - 1] = v;
            }
        }
        _shown += (_hist[History - 1] - _shown) * 0.35;
        InvalidateVisual();
    }

    /// <summary>CPU use since the last call, 0..1 (-1 on the first call or on failure).</summary>
    private double Sample()
    {
        if (!GetSystemTimes(out long idle, out long kernel, out long user)) return -1;
        long total = kernel + user; // kernel time includes idle time
        double v = -1;
        if (_primed && total > _lastTotal)
            v = Math.Clamp(1 - (idle - _lastIdle) / (double)(total - _lastTotal), 0, 1);
        _lastIdle = idle;
        _lastTotal = total;
        _primed = true;
        return v;
    }

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        double gw = w - TextWidth;
        if (gw < 10 || h < 4) return;

        Scheme s = Skin.Current;
        ctx.FillRectangle(new ImmutableSolidColorBrush(Color.FromArgb(90, 0, 0, 0)), new Rect(0, 0, gw, h));

        // bars scroll left smoothly between samples
        double step = gw / (History - 1);
        double shift = _tick / (double)TicksPerSample * step;
        for (int i = 0; i < History; i++)
        {
            double x = i * step - shift;
            if (x + step <= 0) continue;
            double v = _hist[i];
            double bh = Math.Max(1, Math.Round(v * (h - 1)));
            Color c = v > 0.85 ? s.Bad : v > 0.6 ? s.Warn : Skin.Copper(i * 0.08 + 0.4, 1);
            double x0 = Math.Max(0, x), x1 = Math.Min(gw, x + step);
            ctx.FillRectangle(new ImmutableSolidColorBrush(c), new Rect(x0, h - bh, Math.Max(1, x1 - x0 - 0.5), bh));
        }
        ctx.DrawRectangle(null, new ImmutablePen(new ImmutableSolidColorBrush(Skin.WithAlpha(s.Border, 200))), new Rect(0.5, 0.5, gw - 1, h - 1));

        double pct = Math.Round(_shown * 100);
        Color tc = _shown > 0.85 ? s.Bad : _shown > 0.6 ? s.Warn : s.Text;
        var ft = new FormattedText($"{pct:0}%", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(GetValue(TextElement.FontFamilyProperty), FontStyle.Normal, FontWeight.Bold), 12,
            new ImmutableSolidColorBrush(tc));
        ctx.DrawText(ft, new Point(w - ft.Width, (h - ft.Height) / 2));
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out long idleTime, out long kernelTime, out long userTime);
}
