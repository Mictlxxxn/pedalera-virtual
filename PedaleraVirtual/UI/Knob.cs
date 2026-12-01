using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace PedaleraVirtual.UI;

/// <summary>Potenciómetro giratorio dibujado a mano. Arrastra arriba/abajo, rueda del ratón, doble clic = valor por defecto.</summary>
public sealed class Knob : Control
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(Knob),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault | FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty MinimumProperty = DependencyProperty.Register(
        nameof(Minimum), typeof(double), typeof(Knob), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(double), typeof(Knob), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty DefaultValueProperty = DependencyProperty.Register(
        nameof(DefaultValue), typeof(double), typeof(Knob), new PropertyMetadata(double.NaN));
    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(
        nameof(Label), typeof(string), typeof(Knob), new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty DisplayTextProperty = DependencyProperty.Register(
        nameof(DisplayText), typeof(string), typeof(Knob), new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(
        nameof(Accent), typeof(Brush), typeof(Knob), new FrameworkPropertyMetadata(new SolidColorBrush(Color.FromRgb(0xE8, 0xA3, 0x3D)), FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty KnobSizeProperty = DependencyProperty.Register(
        nameof(KnobSize), typeof(double), typeof(Knob), new FrameworkPropertyMetadata(44.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double Minimum { get => (double)GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    public double Maximum { get => (double)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public double DefaultValue { get => (double)GetValue(DefaultValueProperty); set => SetValue(DefaultValueProperty, value); }
    public string Label { get => (string)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    public string DisplayText { get => (string)GetValue(DisplayTextProperty); set => SetValue(DisplayTextProperty, value); }
    public Brush Accent { get => (Brush)GetValue(AccentProperty); set => SetValue(AccentProperty, value); }
    public double KnobSize { get => (double)GetValue(KnobSizeProperty); set => SetValue(KnobSizeProperty, value); }

    private Point _dragStart;
    private double _dragValue;
    private bool _dragging;

    private static readonly Typeface Face = new("Segoe UI");
    private static readonly Typeface FaceBold = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    public Knob()
    {
        Focusable = false;
        Cursor = Cursors.SizeNS;
        ToolTipService.SetInitialShowDelay(this, 400);
    }

    protected override Size MeasureOverride(Size constraint)
    {
        var w = Math.Max(KnobSize + 18, 62);
        return new Size(w, KnobSize + 34);
    }

    private double Normalized => Maximum > Minimum ? Math.Clamp((Value - Minimum) / (Maximum - Minimum), 0, 1) : 0;

    protected override void OnRender(DrawingContext dc)
    {
        var size = KnobSize;
        var cx = ActualWidth / 2;
        var cy = size / 2 + 4;
        var r = size / 2;

        // Fondo transparente para captar el ratón en todo el control
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));

        const double startAngle = 135, sweep = 270;
        var trackPen = new Pen(new SolidColorBrush(Color.FromRgb(0x3A, 0x3F, 0x48)), 3.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        var valuePen = new Pen(Accent, 3.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        DrawArc(dc, trackPen, cx, cy, r + 1, startAngle, sweep);
        var n = Normalized;
        if (n > 0.002) DrawArc(dc, valuePen, cx, cy, r + 1, startAngle, sweep * n);

        // Cuerpo del knob
        var body = new RadialGradientBrush(Color.FromRgb(0x5A, 0x60, 0x6B), Color.FromRgb(0x23, 0x26, 0x2C)) { GradientOrigin = new Point(0.35, 0.3), Center = new Point(0.5, 0.5), RadiusX = 0.7, RadiusY = 0.7 };
        dc.DrawEllipse(body, new Pen(new SolidColorBrush(Color.FromRgb(0x12, 0x14, 0x18)), 1.2), new Point(cx, cy), r - 5, r - 5);
        dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)), 1), new Point(cx, cy), r - 6.5, r - 6.5);

        // Indicador
        var ang = (startAngle + sweep * n) * Math.PI / 180.0;
        var p1 = new Point(cx + Math.Cos(ang) * (r - 16), cy + Math.Sin(ang) * (r - 16));
        var p2 = new Point(cx + Math.Cos(ang) * (r - 7), cy + Math.Sin(ang) * (r - 7));
        dc.DrawLine(new Pen(Brushes.White, 2.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, p1, p2);

        // Etiqueta y valor
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var label = new FormattedText(Label ?? "", CultureInfo.CurrentCulture, FlowDirection.LeftToRight, FaceBold, 10.5, new SolidColorBrush(Color.FromRgb(0xE6, 0xE6, 0xE6)), dpi)
        { MaxTextWidth = ActualWidth, TextAlignment = TextAlignment.Center, Trimming = TextTrimming.CharacterEllipsis, MaxLineCount = 1 };
        dc.DrawText(label, new Point(0, size + 8));
        var val = new FormattedText(DisplayText ?? "", CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Face, 9.5, new SolidColorBrush(Color.FromRgb(0xA9, 0xB1, 0xBD)), dpi)
        { MaxTextWidth = ActualWidth, TextAlignment = TextAlignment.Center, MaxLineCount = 1 };
        dc.DrawText(val, new Point(0, size + 21));
    }

    private static void DrawArc(DrawingContext dc, Pen pen, double cx, double cy, double r, double startDeg, double sweepDeg)
    {
        if (sweepDeg <= 0) return;
        var a0 = startDeg * Math.PI / 180; var a1 = (startDeg + sweepDeg) * Math.PI / 180;
        var p0 = new Point(cx + r * Math.Cos(a0), cy + r * Math.Sin(a0));
        var p1 = new Point(cx + r * Math.Cos(a1), cy + r * Math.Sin(a1));
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(p0, false, false);
            ctx.ArcTo(p1, new Size(r, r), 0, sweepDeg > 180, SweepDirection.Clockwise, true, false);
        }
        geo.Freeze();
        dc.DrawGeometry(null, pen, geo);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (e.ClickCount == 2)
        {
            if (!double.IsNaN(DefaultValue)) Value = DefaultValue;
            e.Handled = true;
            return;
        }
        _dragStart = e.GetPosition(this);
        _dragValue = Value;
        _dragging = true;
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_dragging) return;
        var p = e.GetPosition(this);
        var dy = _dragStart.Y - p.Y;
        var dx = p.X - _dragStart.X;
        var range = Maximum - Minimum;
        var fine = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? 0.2 : 1.0;
        var newVal = _dragValue + (dy + dx * 0.5) / 160.0 * range * fine;
        Value = Math.Clamp(newVal, Minimum, Maximum);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_dragging) { _dragging = false; ReleaseMouseCapture(); }
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        var range = Maximum - Minimum;
        var step = range / ((Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? 200.0 : 40.0);
        Value = Math.Clamp(Value + Math.Sign(e.Delta) * step, Minimum, Maximum);
        e.Handled = true;
    }
}
