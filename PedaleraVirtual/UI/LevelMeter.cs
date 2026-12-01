using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PedaleraVirtual.UI;

/// <summary>Medidor de nivel vertical con retención de pico.</summary>
public sealed class LevelMeter : Control
{
    public static readonly DependencyProperty LevelProperty = DependencyProperty.Register(
        nameof(Level), typeof(double), typeof(LevelMeter),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender, OnLevelChanged));

    public double Level { get => (double)GetValue(LevelProperty); set => SetValue(LevelProperty, value); }

    private double _peak;
    private int _peakHold;

    private static void OnLevelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var m = (LevelMeter)d;
        var v = (double)e.NewValue;
        if (v >= m._peak) { m._peak = v; m._peakHold = 25; }
        else if (--m._peakHold <= 0) m._peak = Math.Max(v, m._peak - 0.01);
    }

    protected override Size MeasureOverride(Size constraint) => new(Math.Min(constraint.Width, 14), double.IsInfinity(constraint.Height) ? 90 : constraint.Height);

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth; var h = ActualHeight;
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(0x06, 0x06, 0x07)), null, new Rect(0, 0, w, h), 2, 2);
        // Conversión a dB para una escala útil (-60..0)
        double ToPos(double lin)
        {
            var db = 20 * Math.Log10(Math.Max(lin, 1e-6));
            return Math.Clamp((db + 60) / 60.0, 0, 1);
        }
        var lvl = ToPos(Level);
        var peak = ToPos(_peak);
        int segs = 20;
        double gap = 1.5;
        double segH = (h - gap * (segs + 1)) / segs;
        for (int i = 0; i < segs; i++)
        {
            double frac = (i + 1) / (double)segs;
            var y = h - gap - (i + 1) * (segH + gap) + gap;
            // Acero para el rango normal, ámbar cerca del límite, rojo al saturar.
            Color c = frac > 0.92 ? Color.FromRgb(0xE0, 0x30, 0x2F) : frac > 0.78 ? Color.FromRgb(0xD9, 0x9A, 0x3A) : Color.FromRgb(0xA7, 0xAD, 0xB5);
            bool on = lvl >= frac - 1e-9;
            var brush = new SolidColorBrush(on ? c : Color.FromArgb(0x22, c.R, c.G, c.B));
            dc.DrawRectangle(brush, null, new Rect(2, y, w - 4, segH));
        }
        if (peak > 0.01)
        {
            var py = h - peak * h;
            dc.DrawRectangle(Brushes.White, null, new Rect(2, Math.Clamp(py, 0, h - 2), w - 4, 2));
        }
    }
}
