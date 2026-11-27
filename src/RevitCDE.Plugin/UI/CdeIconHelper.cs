using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RevitCDE.Plugin.UI
{
    /// <summary>
    /// Generador de iconos vectoriales nítidos para Ribbon y botones de Revit.
    /// Utiliza DrawingVisual y RenderTargetBitmap para renderizado de alta resolución 96 DPI sin depender de archivos externos en disco.
    /// </summary>
    public static class CdeIconHelper
    {
        /// <summary>
        /// Icono de OpenBIM CDE Hub (Cubo BIM Isométrico con Insignia de Sincronización en tonos Azul, Cian y Esmeralda).
        /// </summary>
        public static ImageSource CreateCdeHubIcon(int size = 32)
        {
            DrawingVisual visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen())
            {
                // Fondo circular elegante con sombra suave
                Point center = new Point(size / 2.0, size / 2.0);
                dc.DrawEllipse(
                    new SolidColorBrush(Color.FromArgb(40, 15, 23, 42)),
                    null,
                    center,
                    size * 0.48,
                    size * 0.48
                );

                // Cubo Isométrico 3D (BIM)
                Point topP = new Point(size * 0.50, size * 0.15);
                Point rightP = new Point(size * 0.84, size * 0.32);
                Point bottomP = new Point(size * 0.50, size * 0.49);
                Point leftP = new Point(size * 0.16, size * 0.32);
                Point lowerP = new Point(size * 0.50, size * 0.80);
                Point lowerLeftP = new Point(size * 0.16, size * 0.63);
                Point lowerRightP = new Point(size * 0.84, size * 0.63);

                // Cara Superior (Cian claro)
                StreamGeometry topFace = new StreamGeometry();
                using (var ctx = topFace.Open())
                {
                    ctx.BeginFigure(topP, true, true);
                    ctx.LineTo(rightP, true, false);
                    ctx.LineTo(bottomP, true, false);
                    ctx.LineTo(leftP, true, false);
                }
                topFace.Freeze();
                dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(56, 189, 248)), new Pen(Brushes.White, 0.8), topFace);

                // Cara Frontal Izquierda (Azul eléctrico)
                StreamGeometry leftFace = new StreamGeometry();
                using (var ctx = leftFace.Open())
                {
                    ctx.BeginFigure(leftP, true, true);
                    ctx.LineTo(bottomP, true, false);
                    ctx.LineTo(lowerP, true, false);
                    ctx.LineTo(lowerLeftP, true, false);
                }
                leftFace.Freeze();
                dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(37, 99, 235)), new Pen(Brushes.White, 0.6), leftFace);

                // Cara Frontal Derecha (Azul profundo)
                StreamGeometry rightFace = new StreamGeometry();
                using (var ctx = rightFace.Open())
                {
                    ctx.BeginFigure(bottomP, true, true);
                    ctx.LineTo(rightP, true, false);
                    ctx.LineTo(lowerRightP, true, false);
                    ctx.LineTo(lowerP, true, false);
                }
                rightFace.Freeze();
                dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(29, 78, 216)), new Pen(Brushes.White, 0.6), rightFace);

                // Insignia de Sincronización / CDE (Verde esmeralda ISO 9001)
                Point badgeCenter = new Point(size * 0.74, size * 0.74);
                double badgeR = size * 0.22;
                dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(16, 185, 129)), new Pen(Brushes.White, 1.4), badgeCenter, badgeR, badgeR);

                // Check dentro de la insignia
                Pen checkPen = new Pen(Brushes.White, 1.8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                dc.DrawLine(checkPen, new Point(badgeCenter.X - badgeR * 0.45, badgeCenter.Y), new Point(badgeCenter.X - badgeR * 0.05, badgeCenter.Y + badgeR * 0.40));
                dc.DrawLine(checkPen, new Point(badgeCenter.X - badgeR * 0.05, badgeCenter.Y + badgeR * 0.40), new Point(badgeCenter.X + badgeR * 0.50, badgeCenter.Y - badgeR * 0.35));
            }

            RenderTargetBitmap rtb = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(visual);
            rtb.Freeze();
            return rtb;
        }

        /// <summary>
        /// Icono de Recarga en Caliente (Hot-Reload) con doble flecha circular verde/cian de sincronización.
        /// </summary>
        public static ImageSource CreateReloadIcon(int size = 32)
        {
            DrawingVisual visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen())
            {
                Point center = new Point(size / 2.0, size / 2.0);
                double r = size * 0.35;

                // Fondo suave
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(30, 16, 185, 129)), null, center, size * 0.46, size * 0.46);

                // Arco superior (Verde esmeralda)
                Pen greenPen = new Pen(new SolidColorBrush(Color.FromRgb(16, 185, 129)), 2.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                PathGeometry path1 = new PathGeometry();
                PathFigure fig1 = new PathFigure { StartPoint = new Point(center.X - r, center.Y) };
                fig1.Segments.Add(new ArcSegment(new Point(center.X + r * 0.7, center.Y - r * 0.7), new Size(r, r), 0, false, SweepDirection.Clockwise, true));
                path1.Figures.Add(fig1);
                dc.DrawGeometry(null, greenPen, path1);

                // Flecha 1
                Point arrow1 = new Point(center.X + r * 0.7, center.Y - r * 0.7);
                StreamGeometry tip1 = new StreamGeometry();
                using (var ctx = tip1.Open())
                {
                    ctx.BeginFigure(new Point(arrow1.X + 4.5, arrow1.Y - 4.5), true, true);
                    ctx.LineTo(new Point(arrow1.X - 1.5, arrow1.Y - 5.5), true, false);
                    ctx.LineTo(new Point(arrow1.X + 3.5, arrow1.Y + 0.5), true, false);
                }
                tip1.Freeze();
                dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(16, 185, 129)), null, tip1);

                // Arco inferior (Azul cian)
                Pen cyanPen = new Pen(new SolidColorBrush(Color.FromRgb(56, 189, 248)), 2.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                PathGeometry path2 = new PathGeometry();
                PathFigure fig2 = new PathFigure { StartPoint = new Point(center.X + r, center.Y) };
                fig2.Segments.Add(new ArcSegment(new Point(center.X - r * 0.7, center.Y + r * 0.7), new Size(r, r), 0, false, SweepDirection.Clockwise, true));
                path2.Figures.Add(fig2);
                dc.DrawGeometry(null, cyanPen, path2);

                // Flecha 2
                Point arrow2 = new Point(center.X - r * 0.7, center.Y + r * 0.7);
                StreamGeometry tip2 = new StreamGeometry();
                using (var ctx = tip2.Open())
                {
                    ctx.BeginFigure(new Point(arrow2.X - 4.5, arrow2.Y + 4.5), true, true);
                    ctx.LineTo(new Point(arrow2.X + 1.5, arrow2.Y + 5.5), true, false);
                    ctx.LineTo(new Point(arrow2.X - 3.5, arrow2.Y - 0.5), true, false);
                }
                tip2.Freeze();
                dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(56, 189, 248)), null, tip2);

                // Núcleo central brillante
                dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(245, 158, 11)), new Pen(Brushes.White, 1.0), center, 3.2, 3.2);
            }

            RenderTargetBitmap rtb = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(visual);
            rtb.Freeze();
            return rtb;
        }
    }
}
