using ClientGUI;
using Microsoft.Xna.Framework;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;

namespace DTAClient.DXGUI.Generic;

internal sealed class CompactHologramTabControl(WindowManager windowManager) : XNAClientTabControl(windowManager)
{
    public static XNAClientTabControl Create(WindowManager manager) => CompactHologramButton.UseForCurrentTheme
        ? new CompactHologramTabControl(manager)
        : new XNAClientTabControl(manager);

    private Tab litTab;
    private float sweep = CompactHologramButton.SweepPeriod;

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);
        Tab current = IsDirectlyActive && HoveredTab?.Selectable == true ? HoveredTab : null;
        if (current != litTab)
        {
            litTab = current;
            sweep = current == null ? CompactHologramButton.SweepPeriod : 0f;
        }
        else if (current != null)
        {
            sweep = (sweep + (float)gameTime.ElapsedGameTime.TotalSeconds) % CompactHologramButton.SweepPeriod;
        }
    }

    public override void DrawTab(GameTime gameTime, int x, Tab tab)
    {
        Rectangle control = RenderRectangle();
        var bounds = new Rectangle(control.X + x, control.Y, tab.Width - 1, tab.DefaultTexture.Height);
        bool available = Enabled && tab.Selectable;
        bool hovered = available && tab == litTab;
        float highlight = hovered ? 1f : tab == SelectedTab ? 0.74f : 0f;
        Color caption = available ? CompactHologramButton.CaptionColor(highlight) : TextColorDisabled;
        float sweepTime = hovered ? sweep : CompactHologramButton.SweepPeriod;
        CompactHologramButton.DrawSkin(bounds, tab.Text, FontIndex, caption * Alpha, highlight, sweepTime,
            Alpha * (available ? 1f : 0.45f));
    }
}
