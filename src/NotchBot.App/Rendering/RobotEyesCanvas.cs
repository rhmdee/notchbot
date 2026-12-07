using System.Globalization;
using System.Windows;
using System.Windows.Media;
using NotchBot.Core.Eyes;

namespace NotchBot.App.Rendering;

/// <summary>
/// Pure-vector OLED robot eyes renderer (tighter 7px eye gap, DPI-independent PathGeometry, zero bitmaps).
/// </summary>
public sealed class RobotEyesCanvas : FrameworkElement
{
    private EyeRenderState _state = new(EyeExpression.CursorFollow, EyePalette.IdleWhite, 0, 0, 1.0, 0, false);

    public double EyeScale { get; set; } = 1.0;

    public RobotEyesCanvas()
    {
        SnapsToDevicePixels = false;
        UseLayoutRounding = false;
        IsHitTestVisible = false;
    }

    public void UpdateState(EyeRenderState state)
    {
        _state = state;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (ActualWidth <= 0 || ActualHeight <= 0) return;

        var s = EyeScale;
        var cx = ActualWidth / 2.0;
        var cy = ActualHeight / 2.0;

        var color = ParseColor(_state.AccentHex);
        var brush = new SolidColorBrush(color);
        brush.Freeze();

        // Tighter eye gap: eye width 10, gap 7 -> centers at cx - 8.5*s and cx + 8.5*s
        double eyeW = 10.0 * s;
        double eyeH = 14.0 * s;
        double offsetFromCenter = 8.5 * s;

        switch (_state.Expression)
        {
            case EyeExpression.Dizzy:
                DrawSpiral(dc, cx - offsetFromCenter, cy, 6.2 * s, 2.35, 1.0, _state.PhaseSeconds * 6.5, brush, 1.85 * s);
                DrawSpiral(dc, cx + offsetFromCenter, cy, 6.2 * s, 2.35, -1.0, _state.PhaseSeconds * 6.5, brush, 1.85 * s);
                break;

            case EyeExpression.Thinking:
                // 3 rhythmic staggered bouncing dots
                for (int i = 0; i < 3; i++)
                {
                    double dx = (i - 1) * 10.0 * s;
                    double wave = Math.Sin(_state.PhaseSeconds * 5.8 - i * 0.9);
                    double dy = -wave * 2.8 * s;
                    double alpha = 0.62 + 0.38 * ((wave + 1.0) * 0.5);
                    var dotBrush = new SolidColorBrush(Color.FromArgb((byte)(alpha * 255), color.R, color.G, color.B));
                    dotBrush.Freeze();
                    dc.DrawEllipse(dotBrush, null, new Point(cx + dx, cy + dy), 3.1 * s, 3.1 * s);
                }
                break;

            case EyeExpression.Happy:
                DrawSmileArc(dc, cx - offsetFromCenter, cy, 11.0 * s, 9.0 * s, brush, 2.6 * s);
                DrawSmileArc(dc, cx + offsetFromCenter, cy, 11.0 * s, 9.0 * s, brush, 2.6 * s);
                break;

            case EyeExpression.Alert:
                {
                    double pulse = 1.0 + 0.06 * Math.Sin(_state.PhaseSeconds * 8.0);
                    double ox = _state.LookOffsetX * s;
                    double oy = _state.LookOffsetY * s;
                    DrawCapsule(dc, cx - offsetFromCenter + ox, cy + oy, eyeW * pulse, (eyeH + 1.5 * s) * pulse, brush);
                    DrawCapsule(dc, cx + offsetFromCenter + ox, cy + oy, eyeW * pulse, (eyeH + 1.5 * s) * pulse, brush);

                    var ft = new FormattedText("!", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                        new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
                        12.0 * s, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
                    dc.DrawText(ft, new Point(cx + offsetFromCenter + 8.5 * s, cy - 8.5 * s));
                    break;
                }

            case EyeExpression.Listening:
                {
                    double bounce = Math.Sin(_state.PhaseSeconds * 5.0) * 1.1 * s;
                    double ox = _state.LookOffsetX * s;
                    double oy = _state.LookOffsetY * s + bounce;
                    double h = 8.5 * s * _state.BlinkScaleY;
                    DrawCapsule(dc, cx - offsetFromCenter + ox, cy + oy, 10.5 * s, Math.Max(2.5 * s, h), brush);
                    DrawCapsule(dc, cx + offsetFromCenter + ox, cy + oy, 10.5 * s, Math.Max(2.5 * s, h), brush);
                    break;
                }

            case EyeExpression.Sleepy:
                {
                    var dimBrush = new SolidColorBrush(Color.FromArgb(145, color.R, color.G, color.B));
                    dimBrush.Freeze();
                    DrawCapsule(dc, cx - offsetFromCenter, cy + 1.0 * s, 11.0 * s, 4.2 * s, dimBrush);
                    DrawCapsule(dc, cx + offsetFromCenter, cy + 1.0 * s, 11.0 * s, 4.2 * s, dimBrush);
                    var ft = new FormattedText("z", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                        new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
                        9.0 * s, dimBrush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
                    dc.DrawText(ft, new Point(cx + offsetFromCenter + 8.0 * s, cy - 9.0 * s));
                    break;
                }

            default: // CursorFollow & Blink
                {
                    double ox = _state.LookOffsetX * s;
                    double oy = _state.LookOffsetY * s;
                    double h = Math.Max(2.6 * s, eyeH * _state.BlinkScaleY);
                    double w = eyeW + (1.0 - _state.BlinkScaleY) * 1.5 * s;
                    DrawCapsule(dc, cx - offsetFromCenter + ox, cy + oy, w, h, brush);
                    DrawCapsule(dc, cx + offsetFromCenter + ox, cy + oy, w, h, brush);
                    break;
                }
        }
    }

    private static void DrawCapsule(DrawingContext dc, double cx, double cy, double w, double h, Brush brush)
    {
        var r = Math.Min(w, h) / 2.0;
        dc.DrawRoundedRectangle(brush, null, new Rect(cx - w / 2.0, cy - h / 2.0, w, h), r, r);
    }

    private static void DrawSmileArc(DrawingContext dc, double cx, double cy, double w, double arcLift, Brush brush, double strokeWidth)
    {
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(new Point(cx - w / 2.0, cy + 3.0), false, false);
            ctx.QuadraticBezierTo(new Point(cx, cy - arcLift + 2.0), new Point(cx + w / 2.0, cy + 3.0), true, true);
        }
        geo.Freeze();

        var pen = new Pen(brush, strokeWidth) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        dc.DrawGeometry(null, pen, geo);
    }

    private static void DrawSpiral(DrawingContext dc, double cx, double cy, double maxR, double turns, double dir, double rotAngle, Brush brush, double strokeWidth)
    {
        const int steps = 42;
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            for (int i = 0; i <= steps; i++)
            {
                double frac = i / (double)steps;
                double angle = dir * (frac * turns * Math.PI * 2.0 + rotAngle);
                double r = frac * maxR;
                var pt = new Point(cx + Math.Cos(angle) * r, cy + Math.Sin(angle) * r);
                if (i == 0) ctx.BeginFigure(pt, false, false);
                else ctx.LineTo(pt, true, true);
            }
        }
        geo.Freeze();

        var pen = new Pen(brush, strokeWidth)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        pen.Freeze();
        dc.DrawGeometry(null, pen, geo);
    }

    private static Color ParseColor(string hex)
    {
        try
        {
            return (Color)ColorConverter.ConvertFromString(hex);
        }
        catch
        {
            return Color.FromRgb(248, 250, 252);
        }
    }
}
