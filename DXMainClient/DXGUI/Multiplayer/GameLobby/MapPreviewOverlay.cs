#nullable enable

using System;

using ClientCore.Extensions;

using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;

namespace DTAClient.DXGUI.Multiplayer.GameLobby
{
    /// <summary>
    /// Animates a map preview from its lobby rectangle to a screen-sized viewer.
    /// The preview box retains ownership of the texture.
    /// </summary>
    internal sealed class MapPreviewOverlay : XNAControl
    {
        private const float TransitionSeconds = 0.25f;
        private const int Margin = 24;
        private const int FooterHeight = 32;

        private readonly XNAControl source;
        private Texture2D? texture;
        private Rectangle sourceRectangle;
        private float progress;
        private bool closing;
        private MapPreviewViewport? view;
        private bool trackingDrag;
        private bool dragged;
        private Point dragStart;
        private Vector2 dragOffset;

        public MapPreviewOverlay(WindowManager windowManager, XNAControl source) : base(windowManager)
        {
            this.source = source;
            Name = nameof(MapPreviewOverlay);
            UpdateOrder = int.MaxValue;
            DrawOrder = int.MaxValue;
            Disable();
        }

        public void Show(Texture2D previewTexture, Rectangle previewRectangle)
        {
            texture = previewTexture;
            sourceRectangle = previewRectangle;
            progress = 0f;
            closing = false;
            trackingDrag = false;
            dragged = false;
            ResizeToScreen();
            view = new MapPreviewViewport(new Point(previewTexture.Width, previewTexture.Height), GetViewport());
            WindowManager.SelectedControl = null;
            Enable();
        }

        /// <summary>
        /// Releases the borrowed texture before the preview box replaces it.
        /// </summary>
        public void HideImmediately()
        {
            Disable();
            texture = null;
            progress = 0f;
            view = null;
            trackingDrag = false;
        }

        private void ResizeToScreen()
        {
            ClientRectangle = new Rectangle(0, 0,
                WindowManager.RenderResolutionX, WindowManager.RenderResolutionY);
        }

        private Rectangle GetViewport() => new Rectangle(Margin, Margin,
            Math.Max(1, Width - Margin * 2), Math.Max(1, Height - Margin * 2 - FooterHeight));

        public override void Update(GameTime gameTime)
        {
            if (texture == null || texture.IsDisposed || source.Killed ||
                !source.AppliesToSelfAndAllParents(control => control.Enabled && control.Visible))
            {
                HideImmediately();
                return;
            }

            ResizeToScreen();
            view?.Resize(GetViewport());

            if (trackingDrag && WindowManager.HasFocus && !closing)
                UpdateDrag();
            if (!WindowManager.HasFocus)
                trackingDrag = false;

            if (WindowManager.HasFocus && Keyboard.PressedKeys.Contains(Keys.Escape))
                closing = true;

            float step = (float)gameTime.ElapsedGameTime.TotalSeconds / TransitionSeconds;
            progress = MathHelper.Clamp(progress + (closing ? -step : step), 0f, 1f);

            if (closing && progress <= 0f)
            {
                HideImmediately();
                return;
            }

            base.Update(gameTime);
        }

        public override void OnLeftClick(InputEventArgs inputEventArgs)
        {
            inputEventArgs.Handled = true;
            if (trackingDrag)
                UpdateDrag();

            trackingDrag = false;
            if (!dragged)
                closing = true;
        }

        public override void OnMouseLeftDown(InputEventArgs inputEventArgs)
        {
            base.OnMouseLeftDown(inputEventArgs);
            inputEventArgs.Handled = true;
            dragStart = GetCursorPoint();
            dragOffset = view?.Offset ?? Vector2.Zero;
            dragged = false;
            trackingDrag = !closing && progress >= 1f && view?.ImageBounds.Contains(dragStart) == true;
        }

        private void UpdateDrag()
        {
            Point cursor = GetCursorPoint();
            var delta = new Vector2(cursor.X - dragStart.X, cursor.Y - dragStart.Y);
            if (delta.LengthSquared() > 16f)
                dragged = true;
            if (dragged)
                view?.SetOffset(dragOffset + delta);
            if (!Cursor.LeftDown)
                trackingDrag = false;
        }

        public override void OnMouseScrolled(InputEventArgs inputEventArgs)
        {
            inputEventArgs.Handled = true;
            if (!closing && progress >= 1f)
            {
                view?.ZoomAt(GetCursorPoint(), Cursor.ScrollWheelValue);
                // Rebase a drag if the wheel is used while holding the mouse button.
                dragStart = GetCursorPoint();
                dragOffset = view?.Offset ?? Vector2.Zero;
            }
        }

        public override void OnMiddleClick(InputEventArgs inputEventArgs)
        {
            inputEventArgs.Handled = true;
            if (!closing)
            {
                view?.Reset();
                trackingDrag = false;
            }
        }

        public override void OnRightClick(InputEventArgs inputEventArgs)
        {
            inputEventArgs.Handled = true;
            closing = true;
        }

        public override void Draw(GameTime gameTime)
        {
            if (texture == null || texture.IsDisposed || view == null)
                return;

            float easedProgress = MathHelper.SmoothStep(0f, 1f, progress);
            FillControlArea(Color.Black * (0.8f * easedProgress));

            Rectangle destination = view.ImageBounds;
            var animatedRectangle = new Rectangle(
                (int)MathHelper.Lerp(sourceRectangle.X, destination.X, easedProgress),
                (int)MathHelper.Lerp(sourceRectangle.Y, destination.Y, easedProgress),
                Math.Max(1, (int)MathHelper.Lerp(sourceRectangle.Width, destination.Width, easedProgress)),
                Math.Max(1, (int)MathHelper.Lerp(sourceRectangle.Height, destination.Height, easedProgress)));

            Renderer.PushSettings(new SpriteBatchSettings(SpriteSortMode.Deferred, null,
                SamplerState.LinearClamp, null, null, null));
            if (view.TryGetDrawRectangles(animatedRectangle, out Rectangle textureRectangle, out Rectangle clippedDestination))
                DrawTexture(texture, textureRectangle, clippedDestination, Color.White);
            Renderer.PopSettings();

            string hint = string.Format("Scroll to zoom ({0:0}%) | Drag to pan | Middle-click to reset | Click / Esc to close"
                .L10N("Client:Main:MapPreviewZoomHint"), view.Zoom * 100f);
            Vector2 hintSize = Renderer.GetTextDimensions(hint, 0);

            DrawStringWithShadow(hint, 0, new Vector2((Width - hintSize.X) / 2,
                Height - Margin - hintSize.Y), Color.White * easedProgress);
        }

        public override void Kill()
        {
            HideImmediately();
            base.Kill();
        }
    }
}
