param([string]$OutputPath = (Join-Path $PSScriptRoot '..\DXMainClient\Icons\champion-trophy.png'))
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

public static class ChampionTrophyArtwork
{
    private static Color Hex(string value) { return ColorTranslator.FromHtml(value); }

    private static void Gold(Graphics graphics, GraphicsPath path, RectangleF bounds)
    {
        using (var brush = new LinearGradientBrush(bounds, Hex("#9c6725"), Hex("#f5d483"), 0f))
        using (var edge = new Pen(Hex("#775020"), 1.1f))
        {
            brush.InterpolationColors = new ColorBlend
            {
                Colors = new[] { Hex("#ad762b"), Hex("#f8df99"), Hex("#dfad50"), Hex("#fff0b7"), Hex("#ba8230") },
                Positions = new[] { 0f, .23f, .48f, .66f, 1f }
            };
            graphics.FillPath(brush, path);
            graphics.DrawPath(edge, path);
        }
    }

    public static void Render(string output)
    {
        using (var large = new Bitmap(256, 256, PixelFormat.Format32bppArgb))
        using (var graphics = Graphics.FromImage(large))
        {
            graphics.Clear(Color.Transparent);
            graphics.ScaleTransform(4f, 4f);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.CompositingQuality = CompositingQuality.HighQuality;

            using (var handles = new GraphicsPath())
            {
                handles.AddLines(new[] { new PointF(21, 15), new PointF(11, 15) });
                handles.AddBezier(11, 15, 9, 15, 8, 17, 8, 20);
                handles.AddBezier(8, 20, 8, 30, 14, 36, 25, 36);
                handles.AddLine(25, 36, 26, 31);
                handles.AddBezier(26, 31, 18, 31, 14, 28, 13, 21);
                handles.AddLine(13, 21, 22, 21);
                handles.CloseFigure();
                handles.StartFigure();
                handles.AddLines(new[] { new PointF(43, 15), new PointF(53, 15) });
                handles.AddBezier(53, 15, 55, 15, 56, 17, 56, 20);
                handles.AddBezier(56, 20, 56, 30, 50, 36, 39, 36);
                handles.AddLine(39, 36, 38, 31);
                handles.AddBezier(38, 31, 46, 31, 50, 28, 51, 21);
                handles.AddLine(51, 21, 42, 21);
                handles.CloseFigure();
                Gold(graphics, handles, new RectangleF(8, 15, 48, 22));
            }

            using (var stem = new GraphicsPath())
            {
                stem.AddPolygon(new[] { new PointF(28, 38), new PointF(36, 38), new PointF(35, 46),
                    new PointF(41, 50), new PointF(41, 53), new PointF(23, 53), new PointF(23, 50), new PointF(29, 46) });
                Gold(graphics, stem, new RectangleF(23, 38, 18, 15));
            }

            using (var cup = new GraphicsPath())
            {
                cup.AddLine(18, 12, 46, 12);
                cup.AddLine(46, 12, 43, 29);
                cup.AddBezier(43, 29, 42, 37, 36, 41, 32, 41);
                cup.AddBezier(32, 41, 28, 41, 22, 37, 21, 29);
                cup.CloseFigure();
                Gold(graphics, cup, new RectangleF(18, 12, 28, 29));
            }

            using (var shine = new Pen(Color.FromArgb(190, Hex("#fff2c2")), 1.3f))
                graphics.DrawBezier(shine, 21, 16, 22, 30, 24, 35, 28, 37);

            var star = new PointF[10];
            for (int index = 0; index < star.Length; index++)
            {
                double angle = -Math.PI / 2 + index * Math.PI / 5;
                double radius = index % 2 == 0 ? 6.5 : 2.9;
                star[index] = new PointF(32 + (float)(Math.Cos(angle) * radius), 25 + (float)(Math.Sin(angle) * radius));
            }
            using (var darkGold = new SolidBrush(Hex("#986725")))
            using (var engravedEdge = new Pen(Hex("#ffe7a0"), .7f))
            {
                graphics.FillPolygon(darkGold, star);
                graphics.DrawPolygon(engravedEdge, star);
            }

            using (var rim = new GraphicsPath())
            {
                rim.AddRectangle(new RectangleF(17, 9, 30, 4));
                Gold(graphics, rim, new RectangleF(17, 9, 30, 5));
            }
            using (var basePath = new GraphicsPath())
            {
                basePath.AddPolygon(new[] { new PointF(22, 53), new PointF(42, 53), new PointF(46, 58),
                    new PointF(46, 60), new PointF(18, 60), new PointF(18, 58) });
                Gold(graphics, basePath, new RectangleF(18, 53, 28, 8));
            }

            using (var icon = new Bitmap(64, 64, PixelFormat.Format32bppArgb))
            using (var final = Graphics.FromImage(icon))
            {
                final.CompositingMode = CompositingMode.SourceCopy;
                final.InterpolationMode = InterpolationMode.HighQualityBicubic;
                final.DrawImage(large, new Rectangle(0, 0, 64, 64));
                icon.Save(output, ImageFormat.Png);
            }
        }
    }
}
'@
$fullOutput = [IO.Path]::GetFullPath($OutputPath)
New-Item -ItemType Directory -Force -Path ([IO.Path]::GetDirectoryName($fullOutput)) | Out-Null
[ChampionTrophyArtwork]::Render($fullOutput)
Write-Output 'Generated champion-trophy.png (64x64 RGBA).'
