#nullable enable

using System;
using Microsoft.Xna.Framework;

namespace DTAClient.DXGUI.Multiplayer.GameLobby
{
    /// <summary>Keeps zoom anchored to the cursor and prevents panning the map out of view.</summary>
    internal sealed class MapPreviewViewport
    {
        internal const float MinimumZoom = 0.5f;
        internal const float MaximumZoom = 8f;

        private readonly Point textureSize;
        private Rectangle viewport;
        private Vector2 offset;

        internal MapPreviewViewport(Point textureSize, Rectangle viewport)
        {
            if (textureSize.X <= 0 || textureSize.Y <= 0)
                throw new ArgumentOutOfRangeException(nameof(textureSize));

            this.textureSize = textureSize;
            this.viewport = viewport;
        }

        internal float Zoom { get; private set; } = 1f;
        internal Vector2 Offset => offset;
        internal Rectangle Viewport => viewport;

        private Vector2 ImageSize => new Vector2(textureSize.X, textureSize.Y) *
            (Math.Min(Math.Max(1, viewport.Width) / (float)textureSize.X,
                Math.Max(1, viewport.Height) / (float)textureSize.Y) * Zoom);

        private Vector2 Center => new Vector2(viewport.X + viewport.Width / 2f, viewport.Y + viewport.Height / 2f);
        private Vector2 ImagePosition => Center - ImageSize / 2f + offset;

        internal Rectangle ImageBounds
        {
            get
            {
                Vector2 position = ImagePosition;
                Vector2 size = ImageSize;
                return new Rectangle((int)Math.Round(position.X), (int)Math.Round(position.Y),
                    Math.Max(1, (int)Math.Round(size.X)), Math.Max(1, (int)Math.Round(size.Y)));
            }
        }

        internal void Reset()
        {
            Zoom = 1f;
            offset = Vector2.Zero;
        }

        internal void Resize(Rectangle rectangle)
        {
            if (viewport == rectangle)
                return;

            Vector2 location = (Center - ImagePosition) / ImageSize;
            viewport = rectangle;
            SetOffset((new Vector2(0.5f) - location) * ImageSize);
        }

        internal void ZoomAt(Point cursor, int wheelDelta)
        {
            // The UI normalizes a conventional wheel notch to three units (120 / 40).
            float nextZoom = MathHelper.Clamp(Zoom * (float)Math.Pow(1.2, wheelDelta / 3.0), MinimumZoom, MaximumZoom);
            if (nextZoom == Zoom)
                return;

            var anchor = new Vector2(MathHelper.Clamp(cursor.X, viewport.Left, viewport.Right),
                MathHelper.Clamp(cursor.Y, viewport.Top, viewport.Bottom));
            Vector2 location = (anchor - ImagePosition) / ImageSize;
            Zoom = nextZoom;
            SetOffset(anchor - location * ImageSize - (Center - ImageSize / 2f));
        }

        internal void SetOffset(Vector2 value)
        {
            Vector2 maximum = Vector2.Max(Vector2.Zero, (ImageSize - new Vector2(viewport.Width, viewport.Height)) / 2f);
            offset = new Vector2(MathHelper.Clamp(value.X, -maximum.X, maximum.X),
                MathHelper.Clamp(value.Y, -maximum.Y, maximum.Y));
        }

        internal bool TryGetDrawRectangles(Rectangle imageBounds, out Rectangle source, out Rectangle destination)
        {
            destination = Rectangle.Intersect(imageBounds, viewport);
            source = Rectangle.Empty;
            if (destination.Width <= 0 || destination.Height <= 0)
                return false;

            float scaleX = textureSize.X / (float)imageBounds.Width;
            float scaleY = textureSize.Y / (float)imageBounds.Height;
            int left = Math.Max(0, (int)Math.Floor((destination.Left - imageBounds.Left) * scaleX));
            int top = Math.Max(0, (int)Math.Floor((destination.Top - imageBounds.Top) * scaleY));
            int right = Math.Min(textureSize.X, (int)Math.Ceiling((destination.Right - imageBounds.Left) * scaleX));
            int bottom = Math.Min(textureSize.Y, (int)Math.Ceiling((destination.Bottom - imageBounds.Top) * scaleY));
            source = new Rectangle(left, top, Math.Max(1, right - left), Math.Max(1, bottom - top));
            return true;
        }
    }
}
