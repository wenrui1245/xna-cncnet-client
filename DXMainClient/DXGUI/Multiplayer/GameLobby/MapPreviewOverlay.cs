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
            ResizeToScreen();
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
        }

        private void ResizeToScreen()
        {
            ClientRectangle = new Rectangle(0, 0,
                WindowManager.RenderResolutionX, WindowManager.RenderResolutionY);
        }

        public override void Update(GameTime gameTime)
        {
            if (texture == null || texture.IsDisposed || source.Killed ||
                !source.AppliesToSelfAndAllParents(control => control.Enabled && control.Visible))
            {
                HideImmediately();
                return;
            }

            ResizeToScreen();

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
            closing = true;
        }

        public override void OnRightClick(InputEventArgs inputEventArgs)
        {
            inputEventArgs.Handled = true;
            closing = true;
        }

        public override void Draw(GameTime gameTime)
        {
            if (texture == null || texture.IsDisposed)
                return;

            float easedProgress = MathHelper.SmoothStep(0f, 1f, progress);
            FillControlArea(Color.Black * (0.8f * easedProgress));

            float scale = Math.Min(Math.Max(1, Width - Margin * 2) / (float)texture.Width,
                Math.Max(1, Height - Margin * 2 - FooterHeight) / (float)texture.Height);
            int width = Math.Max(1, (int)(texture.Width * scale));
            int height = Math.Max(1, (int)(texture.Height * scale));
            var destination = new Rectangle((Width - width) / 2, (Height - FooterHeight - height) / 2,
                width, height);
            var animatedRectangle = new Rectangle(
                (int)MathHelper.Lerp(sourceRectangle.X, destination.X, easedProgress),
                (int)MathHelper.Lerp(sourceRectangle.Y, destination.Y, easedProgress),
                Math.Max(1, (int)MathHelper.Lerp(sourceRectangle.Width, destination.Width, easedProgress)),
                Math.Max(1, (int)MathHelper.Lerp(sourceRectangle.Height, destination.Height, easedProgress)));

            Renderer.PushSettings(new SpriteBatchSettings(SpriteSortMode.Deferred, null,
                SamplerState.LinearClamp, null, null, null));
            DrawTexture(texture, animatedRectangle, Color.White);
            Renderer.PopSettings();

            string hint = "Click or press Esc to close".L10N("Client:Main:MapPreviewCloseHint");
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