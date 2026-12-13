using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace BreakReminder.UI
{
    public class ThemePalette
    {
        public bool IsDark { get; set; }
        public SolidColorBrush BgCanvas { get; set; }
        public SolidColorBrush BgCard { get; set; }
        public SolidColorBrush BgSubtle { get; set; }
        public SolidColorBrush BgHover { get; set; }
        public SolidColorBrush Border { get; set; }
        public SolidColorBrush BorderStrong { get; set; }
        public SolidColorBrush TextPrimary { get; set; }
        public SolidColorBrush TextSecondary { get; set; }
        public SolidColorBrush TextMuted { get; set; }

        public SolidColorBrush Accent { get; set; }
        public SolidColorBrush AccentHover { get; set; }
        public SolidColorBrush AccentSoft { get; set; }

        public SolidColorBrush Emerald { get; set; }
        public SolidColorBrush EmeraldSoft { get; set; }

        public SolidColorBrush Cyan { get; set; }
        public SolidColorBrush CyanSoft { get; set; }

        public SolidColorBrush Amber { get; set; }
        public SolidColorBrush AmberSoft { get; set; }

        public SolidColorBrush Slate { get; set; }
        public SolidColorBrush SlateSoft { get; set; }

        public SolidColorBrush RingTrack { get; set; }
        public LinearGradientBrush BrandGradient { get; set; }
        public LinearGradientBrush PrimaryGradient { get; set; }
        public LinearGradientBrush RestGradient { get; set; }
        public LinearGradientBrush RemindGradient { get; set; }
        public LinearGradientBrush SuccessGradient { get; set; }
    }

    public static class Theme
    {
        public static readonly FontFamily MainFont = new FontFamily("Microsoft YaHei UI, Segoe UI");

        public static readonly ThemePalette Dark = BuildDarkPalette();
        public static readonly ThemePalette Light = BuildLightPalette();

        public static ThemePalette Get(string mode)
        {
            return string.Equals(mode, "light", StringComparison.OrdinalIgnoreCase) ? Light : Dark;
        }

        private static ThemePalette BuildDarkPalette()
        {
            ThemePalette p = new ThemePalette();
            p.IsDark = true;
            p.BgCanvas = Brush("#0B1120");
            p.BgCard = Brush("#11192B");
            p.BgSubtle = Brush("#182338");
            p.BgHover = Brush("#1E2C46");
            p.Border = Brush("#24324B");
            p.BorderStrong = Brush("#364869");
            p.TextPrimary = Brush("#F1F5F9");
            p.TextSecondary = Brush("#CBD5E1");
            p.TextMuted = Brush("#8496B0");

            p.Accent = Brush("#6366F1");
            p.AccentHover = Brush("#818CF8");
            p.AccentSoft = Brush("#222952");

            p.Emerald = Brush("#10B981");
            p.EmeraldSoft = Brush("#103330");

            p.Cyan = Brush("#38BDF8");
            p.CyanSoft = Brush("#112E46");

            p.Amber = Brush("#F59E0B");
            p.AmberSoft = Brush("#332917");

            p.Slate = Brush("#94A3B8");
            p.SlateSoft = Brush("#1E293B");

            p.RingTrack = Brush("#1F2D45");
            p.BrandGradient = Gradient("#6366F1", "#38BDF8");
            p.PrimaryGradient = Gradient("#6366F1", "#818CF8");
            p.RestGradient = Gradient("#0EA5E9", "#10B981");
            p.RemindGradient = Gradient("#F59E0B", "#FB7185");
            p.SuccessGradient = Gradient("#10B981", "#34D399");
            return p;
        }

        private static ThemePalette BuildLightPalette()
        {
            ThemePalette p = new ThemePalette();
            p.IsDark = false;
            p.BgCanvas = Brush("#EEF2F7");
            p.BgCard = Brush("#FFFFFF");
            p.BgSubtle = Brush("#F4F7FB");
            p.BgHover = Brush("#E6ECF4");
            p.Border = Brush("#DCE3EE");
            p.BorderStrong = Brush("#C3CEDF");
            p.TextPrimary = Brush("#0F172A");
            p.TextSecondary = Brush("#334155");
            p.TextMuted = Brush("#64748B");

            p.Accent = Brush("#4F46E5");
            p.AccentHover = Brush("#4338CA");
            p.AccentSoft = Brush("#E8ECFF");

            p.Emerald = Brush("#059669");
            p.EmeraldSoft = Brush("#D1FAE5");

            p.Cyan = Brush("#0284C7");
            p.CyanSoft = Brush("#E0F2FE");

            p.Amber = Brush("#D97706");
            p.AmberSoft = Brush("#FEF3C7");

            p.Slate = Brush("#64748B");
            p.SlateSoft = Brush("#E2E8F0");

            p.RingTrack = Brush("#E2E8F0");
            p.BrandGradient = Gradient("#4F46E5", "#0EA5E9");
            p.PrimaryGradient = Gradient("#4F46E5", "#6366F1");
            p.RestGradient = Gradient("#0284C7", "#10B981");
            p.RemindGradient = Gradient("#D97706", "#F97316");
            p.SuccessGradient = Gradient("#059669", "#10B981");
            return p;
        }

        public static SolidColorBrush Brush(string hex)
        {
            Color c = (Color)ColorConverter.ConvertFromString(hex);
            SolidColorBrush b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        public static LinearGradientBrush Gradient(string hexA, string hexB)
        {
            Color a = (Color)ColorConverter.ConvertFromString(hexA);
            Color b = (Color)ColorConverter.ConvertFromString(hexB);
            LinearGradientBrush g = new LinearGradientBrush(a, b, new Point(0, 0), new Point(1, 1));
            g.Freeze();
            return g;
        }

        public static string FormatMmSs(int totalSeconds)
        {
            if (totalSeconds < 0) totalSeconds = 0;
            int mins = totalSeconds / 60;
            int secs = totalSeconds % 60;
            return string.Format("{0:D2}:{1:D2}", mins, secs);
        }

        public static string FormatDurationCn(int totalSeconds)
        {
            if (totalSeconds < 60)
            {
                return string.Format("{0} 秒", totalSeconds);
            }
            int hours = totalSeconds / 3600;
            int mins = (totalSeconds % 3600) / 60;
            if (hours > 0)
            {
                return string.Format("{0}h {1}m", hours, mins);
            }
            return string.Format("{0} 分钟", mins);
        }

        public static Button CreatePillButton(string text, System.Windows.Media.Brush bg, System.Windows.Media.Brush fg, System.Windows.Media.Brush hoverBg, double height, double fontSize, double horizontalPadding, double radius)
        {
            Button btn = new Button();
            btn.Content = text;
            btn.Height = height;
            btn.FontFamily = MainFont;
            btn.FontSize = fontSize;
            btn.FontWeight = FontWeights.SemiBold;
            btn.Foreground = fg;
            btn.Background = bg;
            btn.BorderThickness = new Thickness(0);
            btn.Cursor = System.Windows.Input.Cursors.Hand;
            btn.Padding = new Thickness(horizontalPadding, 0, horizontalPadding, 0);

            ApplyButtonTemplate(btn, hoverBg, radius, null);
            return btn;
        }

        public static void ApplyButtonTemplate(Button btn, System.Windows.Media.Brush hoverBg, double radius, System.Windows.Media.Brush borderBrush)
        {
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "bd";
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            if (borderBrush != null)
            {
                border.SetValue(Border.BorderBrushProperty, borderBrush);
                border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            }

            FrameworkElementFactory presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(presenter);

            tpl.VisualTree = border;

            Trigger hoverTrigger = new Trigger();
            hoverTrigger.Property = UIElement.IsMouseOverProperty;
            hoverTrigger.Value = true;
            hoverTrigger.Setters.Add(new Setter(Border.BackgroundProperty, hoverBg, "bd"));
            tpl.Triggers.Add(hoverTrigger);

            Trigger pressedTrigger = new Trigger();
            pressedTrigger.Property = Button.IsPressedProperty;
            pressedTrigger.Value = true;
            pressedTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 0.85, "bd"));
            tpl.Triggers.Add(pressedTrigger);

            btn.Template = tpl;
        }

        public static Geometry BuildArcGeometry(double centerX, double centerY, double radius, double progressRatio)
        {
            if (progressRatio <= 0.001)
            {
                return Geometry.Empty;
            }
            if (progressRatio >= 0.999)
            {
                progressRatio = 0.999;
            }

            double startAngle = -90.0;
            double sweepAngle = progressRatio * 360.0;
            double startRad = startAngle * Math.PI / 180.0;
            double endRad = (startAngle + sweepAngle) * Math.PI / 180.0;

            Point startPoint = new Point(
                centerX + radius * Math.Cos(startRad),
                centerY + radius * Math.Sin(startRad));
            Point endPoint = new Point(
                centerX + radius * Math.Cos(endRad),
                centerY + radius * Math.Sin(endRad));

            bool isLargeArc = sweepAngle > 180.0;

            PathFigure figure = new PathFigure();
            figure.StartPoint = startPoint;
            figure.IsClosed = false;
            figure.Segments.Add(new ArcSegment(
                endPoint,
                new Size(radius, radius),
                0.0,
                isLargeArc,
                SweepDirection.Clockwise,
                true));

            PathGeometry geom = new PathGeometry();
            geom.Figures.Add(figure);
            return geom;
        }
    }
}
