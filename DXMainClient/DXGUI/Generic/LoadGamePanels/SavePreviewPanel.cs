#nullable enable

using System;
using System.Buffers.Binary;
using System.IO;

using ClientCore;

using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

using Rampastring.Tools;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;

using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

using Color = Microsoft.Xna.Framework.Color;
using XnaRectangle = Microsoft.Xna.Framework.Rectangle;

namespace DTAClient.DXGUI.Generic.LoadGamePanels;

/// <summary>
/// Displays the preview image of a saved game. The preview images are generated
/// by the Phobos SaveShot game extension, which writes a 16-bit BMP named after
/// each saved game into the "Thumbs" sub-directory of the saved games directory
/// when the game is saved.
/// </summary>
public sealed class SavePreviewPanel : XNAPanel
{
    private const string SAVED_GAMES_DIRECTORY = "Saved Games";
    private const string THUMBS_DIRECTORY = "Thumbs";
    private const string THUMBNAIL_EXTENSION = ".bmp";

    /// <summary>Margin between the panel's borders and the drawn image, in pixels.</summary>
    private const int IMAGE_MARGIN = 4;

    private Texture2D? previewTexture;
    private string? currentThumbKey;

    public SavePreviewPanel(WindowManager windowManager) : base(windowManager)
    {
    }

    /// <summary>
    /// Updates the panel to show the preview image of the given saved game file.
    /// Does nothing if the saved game has no preview image or the image cannot be loaded.
    /// </summary>
    /// <param name="saveFileName">The saved game's file name (with extension).</param>
    public void SetSaveFileName(string? saveFileName)
    {
        string? baseName = Path.GetFileNameWithoutExtension(saveFileName);

        if (string.IsNullOrWhiteSpace(baseName))
        {
            ClearPreview();
            return;
        }

        FileInfo thumbnailFile = SafePath.GetFile(ProgramConstants.GamePath,
            SAVED_GAMES_DIRECTORY, THUMBS_DIRECTORY, baseName + THUMBNAIL_EXTENSION);

        if (!thumbnailFile.Exists)
        {
            ClearPreview();
            return;
        }

        // Include the thumb's last write time in the key so a re-saved game
        // refreshes the preview instead of showing a stale image.
        string key = thumbnailFile.FullName + "|" + thumbnailFile.LastWriteTimeUtc.Ticks;

        if (previewTexture != null && string.Equals(key, currentThumbKey, StringComparison.Ordinal))
            return;

        ClearPreview();
        currentThumbKey = key;
        previewTexture = TryLoadThumbnail(thumbnailFile.FullName);
    }

    /// <summary>Clears the currently displayed preview image.</summary>
    public void ClearPreview()
    {
        previewTexture?.Dispose();
        previewTexture = null;
        currentThumbKey = null;
    }

    protected override void DrawPanel()
    {
        DrawBackgroundTexture(BackgroundTexture, RemapColor);

        Texture2D? texture = previewTexture;
        if (texture == null || texture.IsDisposed)
            return;

        int availW = Math.Max(1, Width - IMAGE_MARGIN * 2);
        int availH = Math.Max(1, Height - IMAGE_MARGIN * 2);

        float scale = Math.Min(availW / (float)texture.Width, availH / (float)texture.Height);
        int drawW = Math.Max(1, (int)(texture.Width * scale));
        int drawH = Math.Max(1, (int)(texture.Height * scale));

        var destRectangle = new XnaRectangle((Width - drawW) / 2, (Height - drawH) / 2, drawW, drawH);
        DrawTexture(texture, destRectangle, Color.White);
    }

    public override void Kill()
    {
        ClearPreview();
        base.Kill();
    }

    /// <summary>
    /// Loads the given BMP file into a texture. 16-bit BMPs written by the game
    /// (BI_BITFIELDS with 565/555 masks) are decoded manually for reliability;
    /// any other BMP format is decoded with ImageSharp.
    /// </summary>
    private static Texture2D? TryLoadThumbnail(string path)
    {
        try
        {
            Image<Rgba32>? decoded = TryDecode16BitBmp(path);

            if (decoded != null)
            {
                using (decoded)
                    return AssetLoader.TextureFromImage(decoded);
            }

            using var image = Image.Load(path);
            return AssetLoader.TextureFromImage(image);
        }
        catch (Exception ex)
        {
            Logger.Log("SavePreviewPanel: loading thumbnail " + path + " failed! Message: " + ex.Message);
            return null;
        }
    }

    /// <summary>
    /// Decodes a 16-bit BMP (BI_BITFIELDS / BI_RGB, top-down or bottom-up) into
    /// an RGBA image. Returns null if the file is not a supported 16-bit BMP.
    /// </summary>
    private static Image<Rgba32>? TryDecode16BitBmp(string path)
    {
        byte[] data = File.ReadAllBytes(path);

        if (data.Length < 54 || data[0] != 0x42 || data[1] != 0x4D) // "BM"
            return null;

        int headerSize = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(14));
        if (headerSize < 40)
            return null;

        short bitsPerPixel = BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(28));
        if (bitsPerPixel != 16)
            return null;

        // 0 = BI_RGB (untagged 555), 3 = BI_BITFIELDS (Phobos writes explicit masks)
        int compression = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(30));
        if (compression != 0 && compression != 3)
            return null;

        int width = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(18));
        int height = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(22));
        if (width <= 0 || width > 4096 || height == 0 || Math.Abs(height) > 4096)
            return null;

        bool topDown = height < 0;
        int rows = Math.Abs(height);

        int stride = (width * 2 + 3) / 4 * 4;
        uint dataOffset = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(10));
        if (dataOffset + (long)rows * stride > data.Length)
            return null;

        // Phobos' SaveShot writes the channel masks right after the 40-byte
        // info header. Defaults cover the game's native 565 layout.
        uint maskR = 0xF800, maskG = 0x07E0, maskB = 0x001F;
        if (compression == 3 && dataOffset >= 54 && data.Length >= 66)
        {
            maskR = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(54));
            maskG = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(58));
            maskB = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(62));
        }

        var pixels = new Rgba32[width * rows];

        for (int row = 0; row < rows; row++)
        {
            int srcRow = topDown ? row : rows - 1 - row;
            int lineStart = (int)dataOffset + srcRow * stride;
            int destRow = row * width;

            for (int x = 0; x < width; x++)
            {
                ushort pixel = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(lineStart + x * 2));
                pixels[destRow + x] = new Rgba32(
                    ExpandChannel(pixel, maskR),
                    ExpandChannel(pixel, maskG),
                    ExpandChannel(pixel, maskB),
                    255);
            }
        }

        return Image.LoadPixelData(pixels, width, rows);
    }

    /// <summary>Expands a masked channel of a 16-bit pixel to a full 8-bit value.</summary>
    private static byte ExpandChannel(ushort pixel, uint mask)
    {
        if (mask == 0)
            return 0;

        // The 555/565 masks are contiguous; after shifting out the low zero
        // bits, the remaining mask value is the channel's maximum value.
        int shift = 0;
        uint maxValue = mask;
        while ((maxValue & 1) == 0)
        {
            maxValue >>= 1;
            shift++;
        }

        uint value = (uint)((pixel >> shift) & maxValue);

        return (byte)(value * 255 / maxValue);
    }
}
