param(
    [Parameter(Mandatory)][string]$SourceMap,
    [string]$Output
)

$ErrorActionPreference = 'Stop'
if (-not $Output) { $Output = Join-Path $PSScriptRoot '../DXMainClient/CampaignAssets/world.png' }
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

public static class CampaignMapProjection
{
    // Robinson projection tables sampled every five degrees of latitude.
    private static readonly double[] Width = {1,.9986,.9954,.99,.9822,.973,.96,.9427,.9216,.8962,.8679,.835,.7986,.7597,.7186,.6732,.6213,.5722,.5322};
    private static readonly double[] Height = {0,.062,.124,.186,.248,.31,.372,.434,.4958,.5571,.6176,.6769,.7346,.7903,.8435,.8936,.9394,.9761,1};

    public static void Convert(string source, string output)
    {
        using (var image = new Bitmap(source))
        using (var map = new Bitmap(4096, 2048, PixelFormat.Format32bppArgb))
        {
            if (image.Width != 7752 || image.Height != 3498)
                throw new ArgumentException("The source must be the calibrated 7752 x 3498 campaign map export.");

            var data = image.LockBits(new Rectangle(0, 0, image.Width, image.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            byte[] pixels = new byte[data.Stride * data.Height];
            Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            image.UnlockBits(data);

            var result = map.LockBits(new Rectangle(0, 0, map.Width, map.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            byte[] projected = new byte[result.Stride * result.Height];
            double scale = image.Width / 1100d;
            for (int y = 0; y < map.Height; ++y)
            {
                double latitude = 90 - (y + .5) * 180 / map.Height;
                double row = Math.Abs(latitude) / 5;
                int i = Math.Min(17, (int)row);
                double t = row - i;
                double width = Width[i] + (Width[i + 1] - Width[i]) * t;
                double height = Height[i] + (Height[i + 1] - Height[i]) * t;
                double mapY = 284.5 - Math.Sign(latitude) * height * 90 * 2.9833333333;
                int sy = (int)(mapY * scale);
                if (sy < 0 || sy >= image.Height) continue;

                for (int x = 0; x < map.Width; ++x)
                {
                    double longitude = (x + .5) * 360 / map.Width - 180;
                    double mapX = 548.25 + longitude * width * 2.9395833333;
                    int sx = (int)(mapX * scale);
                    // The legend and attribution belong to the flat export, not the map surface.
                    if (sx < 0 || sx >= image.Width || (mapX >= 81 && mapX <= 147 && mapY >= 300 && mapY <= 351) || (mapX >= 896 && mapY >= 474)) continue;

                    int src = sy * data.Stride + sx * 4;
                    if (pixels[src] > 248 && pixels[src + 1] > 248 && pixels[src + 2] > 248) continue;

                    int dst = y * result.Stride + x * 4;
                    projected[dst] = pixels[src];
                    projected[dst + 1] = pixels[src + 1];
                    projected[dst + 2] = pixels[src + 2];
                    projected[dst + 3] = 255;
                }
            }
            Marshal.Copy(projected, 0, result.Scan0, projected.Length);
            map.UnlockBits(result);
            map.Save(output, ImageFormat.Png);
        }
    }
}
'@

$outputPath = [IO.Path]::GetFullPath($Output)
[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($outputPath)) | Out-Null
[CampaignMapProjection]::Convert((Resolve-Path -LiteralPath $SourceMap).Path, $outputPath)
