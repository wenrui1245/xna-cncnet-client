#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;

using ClientCore.Extensions;
using ClientCore.I18N;
using ClientGUI;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;
using SixLabors.ImageSharp.PixelFormats;

namespace DTAClient.DXGUI.Generic;

internal sealed class TechTreeWindow : XNAWindow
{
    private const int Gap = 8;
    private const int UnitRowHeight = 101;
    private const int SourceRowHeight = 40;
    private static readonly Color Background = new(6, 16, 25);
    private static readonly Color Surface = new(12, 26, 38);
    private static readonly Color PrimaryText = new(222, 235, 243);
    private static readonly Color Secondary = new(148, 174, 193);
    private static readonly Color[] FactionColors = [new(94, 193, 253), new(255, 121, 111), new(211, 152, 250)];

    private readonly Action returnToExtras;
    private readonly List<HitTarget> targets = new();
    private TechTreeCatalog catalog = null!;
    private Texture2D icons = null!;
    private Texture2D identities = null!;
    private XNAClientButton closeButton = null!;
    private int language;
    private int factionIndex;
    private int countryIndex;
    private int tier = 1;
    private int branchIndex;
    private int branchScroll;
    private int gridScroll;
    private int unitIndex;
    private string[] branches = [];
    private TechTreeEntry[] tierEntries = [];
    private TechTreeEntry[] displayedEntries = [];
    private Rectangle sourcePanel;
    private Rectangle unitPanel;

    private enum Target { Faction, Country, Tier, Branch, Unit }
    private readonly record struct HitTarget(Rectangle Bounds, Target Kind, int Index);

    public TechTreeWindow(WindowManager windowManager, Action returnToExtras) : base(windowManager)
    {
        this.returnToExtras = returnToExtras;
    }

    private TechTreeFaction Faction => catalog.Factions[factionIndex];
    private TechTreeCountry Country => Faction.Countries[countryIndex];
    private Color Accent => FactionColors[factionIndex];
    private int Columns => Math.Max(1, (unitPanel.Width - Gap) / 114);
    private int Rows => Math.Max(1, (unitPanel.Height - Gap) / UnitRowHeight);
    private int VisibleSources => Math.Max(1, (sourcePanel.Height - 34) / SourceRowHeight);

    public override void Initialize()
    {
        Name = nameof(TechTreeWindow);
        catalog = TechTreeCatalog.Read();
        icons = LoadAtlas("icons.png");
        identities = LoadAtlas("identities.png");
        string locale = Translation.Instance.LocaleCode;
        language = locale.StartsWith("zh-Hant", StringComparison.OrdinalIgnoreCase) ? 2
            : locale.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? 1 : 0;

        closeButton = new XNAClientButton(WindowManager)
        {
            Name = "btnTechTreeClose",
            ClientRectangle = new Rectangle(0, 0, UIDesignConstants.BUTTON_WIDTH_133, UIDesignConstants.BUTTON_HEIGHT),
            Text = "Back".L10N("Client:TechTree:Back")
        };
        closeButton.LeftClick += (_, _) => Close();
        AddChild(closeButton);
        base.Initialize();
        BackgroundTexture = AssetLoader.CreateTexture(Background, 1, 1);
        PanelBackgroundDrawMode = PanelBackgroundImageDrawMode.STRETCHED;
        DrawBorders = false;
        Layout();
        SelectTier();
        WindowManager.RenderResolutionChanged += OnResolutionChanged;
    }

    public void Open()
    {
        XNAControl modal = Parent ?? this;
        WindowManager.RemoveControl(modal);
        WindowManager.AddControl(modal);
        WindowManager.ReorderControls();
        Layout();
        Enable();
    }

    private void Close()
    {
        Disable();
        returnToExtras();
    }

    private void OnResolutionChanged(object? sender, EventArgs e)
    {
        (Parent as DarkeningPanel)?.SetPositionAndSize();
        Layout();
    }

    private void Layout()
    {
        int width = Math.Min(1216, WindowManager.RenderResolutionX - 24);
        int height = Math.Min(724, WindowManager.RenderResolutionY - 24);
        ClientRectangle = new Rectangle(0, 0, width, height);
        WindowManager.CenterControlOnScreen(this);
        closeButton.ClientRectangle = new Rectangle(Width - UIDesignConstants.BUTTON_WIDTH_133 - 18, 14,
            UIDesignConstants.BUTTON_WIDTH_133, UIDesignConstants.BUTTON_HEIGHT);

        int bodyX = RailWidth + 30;
        int bodyWidth = Width - bodyX - 16;
        int sourceWidth = Math.Min(208, bodyWidth / 3);
        int bodyHeight = Math.Max(128, Height - 306);
        sourcePanel = new Rectangle(bodyX, 170, sourceWidth, bodyHeight);
        unitPanel = new Rectangle(sourcePanel.Right + 10, 170, bodyWidth - sourceWidth - 10, bodyHeight);
        ClampScroll();
    }

    private int RailWidth => Math.Min(204, Width / 4);
    private string Label(string[] names) => names[language];
    private string ObjectName(string id) => Label(catalog.Objects[id].Names);

    private void SelectTier()
    {
        tierEntries = Country.Entries.Where(entry => entry.Tier == tier)
            .OrderBy(entry => catalog.Objects[entry.Id].Category switch
            {
                "License" or "Protocol" => 0,
                "Superweapon" => 1,
                "Building" => 2,
                "Infantry" => 3,
                _ => 4
            })
            .ThenBy(entry => ObjectName(entry.Id), StringComparer.CurrentCulture)
            .ToArray();
        branches = tierEntries.SelectMany(entry => entry.Sources).Distinct()
            .OrderBy(id => ObjectName(id), StringComparer.CurrentCulture).ToArray();
        branchIndex = 0;
        branchScroll = 0;
        SelectBranch();
    }

    private void SelectBranch()
    {
        displayedEntries = branchIndex == 0 ? tierEntries :
            tierEntries.Where(entry => entry.Sources.Contains(branches[branchIndex - 1])).ToArray();
        if (branchIndex > 0)
        {
            string source = branches[branchIndex - 1];
            if (catalog.Objects[source].Category == "Protocol")
            {
                // A protocol can grant access to a building that still requires a later tech tier.
                TechTreeEntry[] unlocks = Country.Entries
                    .Where(entry => entry.Id != source && (entry.Sources.Contains(source) ||
                        entry.GrantedBy?.Contains(source) == true ||
                        entry.Needs.Any(group => group.Length == 1 && group[0] == source)))
                    .OrderBy(entry => entry.Tier)
                    .ThenBy(entry => ObjectName(entry.Id), StringComparer.CurrentCulture)
                    .ToArray();
                if (unlocks.Length > 0)
                    displayedEntries = unlocks;
            }
        }

        gridScroll = 0;
        unitIndex = 0;
    }

    private void ClampScroll()
    {
        branchScroll = Math.Max(0, Math.Min(branchScroll, branches.Length + 1 - VisibleSources));
        int totalRows = (displayedEntries.Length + Columns - 1) / Columns;
        gridScroll = Math.Max(0, Math.Min(gridScroll, totalRows - Rows));
    }

    public override void OnMouseScrolled(InputEventArgs e)
    {
        Point pointer = GetCursorPoint();
        int step = -Math.Sign(Cursor.ScrollWheelValue);
        if (sourcePanel.Contains(pointer))
            branchScroll += step;
        else if (unitPanel.Contains(pointer))
            gridScroll += step;
        else
            return;

        ClampScroll();
        e.Handled = true;
    }

    public override void OnLeftClick(InputEventArgs e)
    {
        Point pointer = GetCursorPoint();
        foreach (HitTarget target in targets)
        {
            if (!target.Bounds.Contains(pointer))
                continue;

            switch (target.Kind)
            {
                case Target.Faction:
                    factionIndex = target.Index;
                    countryIndex = 0;
                    SelectTier();
                    break;
                case Target.Country:
                    countryIndex = target.Index;
                    SelectTier();
                    break;
                case Target.Tier:
                    tier = target.Index;
                    SelectTier();
                    break;
                case Target.Branch:
                    branchIndex = target.Index;
                    SelectBranch();
                    break;
                case Target.Unit:
                    unitIndex = target.Index;
                    break;
            }

            e.Handled = true;
            return;
        }
    }

    public override void Update(GameTime gameTime)
    {
        if (Parent?.IsActive == true && Keyboard.PressedKeys.Contains(Keys.Escape))
            Close();

        base.Update(gameTime);
    }

    public override void Draw(GameTime gameTime)
    {
        base.Draw(gameTime);
        targets.Clear();
        Point pointer = IsActive ? GetCursorPoint() : new Point(-1, -1);
        DrawRectangle(new Rectangle(0, 0, Width, Height), Accent * 0.58f);
        DrawStringWithShadow("Tech Tree".L10N("Client:TechTree:Title"), 1, new Vector2(16, 15), PrimaryText);
        FillRectangle(new Rectangle(16, 47, Width - 32, 1), Accent * 0.38f);
        DrawNavigation(pointer);
        DrawTiers(pointer);
        DrawSources(pointer);
        DrawUnits(pointer);
        DrawDetails();
    }

    private void DrawNavigation(Point pointer)
    {
        FillRectangle(new Rectangle(16, 58, RailWidth, Height - 74), Surface);
        for (int i = 0; i < catalog.Factions.Length; i++)
        {
            TechTreeFaction faction = catalog.Factions[i];
            var bounds = new Rectangle(24, 67 + i * 55, RailWidth - 16, 50);
            DrawChoice(bounds, Target.Faction, i, factionIndex == i, pointer, FactionColors[i]);
            DrawIdentity(faction.Logo, new Rectangle(bounds.X + 2, bounds.Y + 4, 71, 42));
            DrawLabel(Label(faction.Names), 0, bounds.X + 75, bounds.Y + 17, bounds.Width - 80, PrimaryText);
        }

        DrawStringWithShadow("Subfactions".L10N("Client:TechTree:Subfactions"), 0, new Vector2(24, 244), Secondary);
        for (int i = 0; i < Faction.Countries.Length; i++)
        {
            TechTreeCountry country = Faction.Countries[i];
            var bounds = new Rectangle(24, 267 + i * 51, RailWidth - 16, 46);
            DrawChoice(bounds, Target.Country, i, countryIndex == i, pointer, Accent);
            DrawIdentity(country.Flag, new Rectangle(bounds.X + 4, bounds.Y + 6, 60, 35));
            DrawLabel(Label(country.Names), 0, bounds.X + 66, bounds.Y + 14, bounds.Width - 68, PrimaryText);
        }
    }

    private void DrawTiers(Point pointer)
    {
        int x = sourcePanel.X;
        int totalWidth = unitPanel.Right - x;
        var banner = new Rectangle(x, 58, totalWidth, 63);
        FillRectangle(banner, Surface);
        FillRectangle(new Rectangle(x, banner.Y, 3, banner.Height), Accent);
        DrawIdentity(Faction.Logo, new Rectangle(x + 8, 61, 92, 54));
        DrawIdentity(Country.Flag, new Rectangle(x + 105, 65, 88, 51));
        DrawLabel(Label(Country.Names), 1, x + 203, 71, banner.Width - 216, PrimaryText);
        DrawLabel(Label(Faction.Names), 0, x + 203, 94, banner.Width - 216, Secondary);

        int tabWidth = (totalWidth - Gap * 3) / 4;
        for (int i = 1; i <= 4; i++)
        {
            string label = i == 4 ? "Infiltration".L10N("Client:TechTree:Infiltration") : "T" + i;
            var bounds = new Rectangle(x + (i - 1) * (tabWidth + Gap), 130, tabWidth, 32);
            DrawChoice(bounds, Target.Tier, i, tier == i, pointer, Accent);
            int textWidth = (int)Renderer.GetTextDimensions(label, 0).X;
            DrawLabel(label, 0, bounds.X + Math.Max(5, (tabWidth - textWidth) / 2), bounds.Y + 8, tabWidth - 10, PrimaryText);
        }
    }

    private void DrawSources(Point pointer)
    {
        FillRectangle(sourcePanel, Surface);
        string heading = tier == 4 ? "Infiltration targets".L10N("Client:TechTree:SpyTargets")
            : "Unlock sources".L10N("Client:TechTree:UnlockSources");
        DrawLabel(heading, 0, sourcePanel.X + 9, sourcePanel.Y + 8, sourcePanel.Width - 16, Secondary);
        for (int row = 0; row < VisibleSources && branchScroll + row <= branches.Length; row++)
        {
            int index = branchScroll + row;
            var bounds = new Rectangle(sourcePanel.X + 5, sourcePanel.Y + 30 + row * SourceRowHeight,
                sourcePanel.Width - 13, SourceRowHeight - 3);
            DrawChoice(bounds, Target.Branch, index, branchIndex == index, pointer, Accent);
            if (index == 0)
            {
                DrawLabel("All unlocks".L10N("Client:TechTree:AllUnlocks"), 0,
                    bounds.X + 9, bounds.Y + 10, bounds.Width - 16, PrimaryText);
            }
            else
            {
                string code = branches[index - 1];
                DrawIcon(catalog.Objects[code].Icon, new Rectangle(bounds.X + 2, bounds.Y + 1, 46, 35));
                DrawLabel(ObjectName(code), 0, bounds.X + 49, bounds.Y + 10, bounds.Width - 52, PrimaryText);
            }
        }

        DrawScroll(sourcePanel, branchScroll, VisibleSources, branches.Length + 1, 30);
    }

    private void DrawUnits(Point pointer)
    {
        FillRectangle(unitPanel, Surface);
        if (displayedEntries.Length == 0)
        {
            DrawStringWithShadow("No entries at this tier".L10N("Client:TechTree:Empty"), 0,
                new Vector2(unitPanel.X + 10, unitPanel.Y + 12), Secondary);
            return;
        }

        int columns = Columns;
        int cellWidth = (unitPanel.Width - 12) / columns;
        int pageStart = gridScroll * columns;
        for (int i = 0; i < Rows * columns && pageStart + i < displayedEntries.Length; i++)
        {
            int index = pageStart + i;
            TechTreeEntry entry = displayedEntries[index];
            TechTreeObject unit = catalog.Objects[entry.Id];
            var bounds = new Rectangle(unitPanel.X + 5 + i % columns * cellWidth,
                unitPanel.Y + 5 + i / columns * UnitRowHeight, cellWidth - 4, UnitRowHeight - 5);
            DrawChoice(bounds, Target.Unit, index, unitIndex == index, pointer, Accent);
            DrawIcon(unit.Icon, new Rectangle(bounds.Center.X - 40, bounds.Y + 3, 80, 60));
            string name = Label(unit.Names);
            if (entry.Tier != tier)
                name += " · T" + entry.Tier;

            var lines = Renderer.GetFixedTextLines(name, 0, bounds.Width - 8);
            for (int line = 0; line < Math.Min(2, lines.Count); line++)
            {
                int width = (int)Renderer.GetTextDimensions(lines[line], 0).X;
                DrawLabel(lines[line], 0, bounds.X + Math.Max(4, (bounds.Width - width) / 2),
                    bounds.Y + 64 + 15 * line, bounds.Width - 8, PrimaryText);
            }
        }

        DrawScroll(unitPanel, gridScroll, Rows, (displayedEntries.Length + columns - 1) / columns, 5);
    }

    private void DrawDetails()
    {
        var bounds = new Rectangle(sourcePanel.X, sourcePanel.Bottom + 10, unitPanel.Right - sourcePanel.X,
            Height - sourcePanel.Bottom - 26);
        FillRectangle(bounds, Surface);
        if (displayedEntries.Length == 0)
            return;

        TechTreeEntry entry = displayedEntries[unitIndex];
        TechTreeObject unit = catalog.Objects[entry.Id];
        DrawIcon(unit.Icon, new Rectangle(bounds.X + 3, bounds.Y + 7, 80, 60));
        int x = bounds.X + 88;
        int width = bounds.Width - 99;
        DrawLabel(Label(unit.Names) + "  ·  " + CategoryName(unit.Category), 1, x, bounds.Y + 9, width, PrimaryText);

        int y = bounds.Y + 34;
        if (entry.Stolen.Length > 0)
            DrawDetailLine("Infiltrate".L10N("Client:TechTree:Infiltrate"), string.Join(" + ", entry.Stolen.Select(ObjectName)), x, width, ref y, bounds.Bottom);
        if (entry.Needs.Length > 0)
        {
            string or = "or".L10N("Client:TechTree:Or");
            var groups = entry.Needs.Select(group => group.Select(ObjectName).Distinct().ToArray())
                .Select(names => names.Length == 1 ? names[0] : "(" + string.Join(" " + or + " ", names) + ")").Distinct();
            DrawDetailLine("Requires".L10N("Client:TechTree:Requires"), string.Join(" + ", groups), x, width, ref y, bounds.Bottom);
        }

        if (entry.GrantedBy is { Length: > 0 })
        {
            DrawDetailLine("Also granted by".L10N("Client:TechTree:GrantedBy"),
                string.Join(" / ", entry.GrantedBy.Select(ObjectName)), x, width, ref y, bounds.Bottom);
        }

        if (entry.Blocks.Length > 0)
        {
            DrawDetailLine("Unavailable with".L10N("Client:TechTree:BlockedBy"),
                string.Join(" / ", entry.Blocks.Select(ObjectName).Distinct()), x, width, ref y, bounds.Bottom);
        }

        string[]? protocolEffect = unit.ProtocolEffect ??
            (branchIndex > 0 ? catalog.Objects[branches[branchIndex - 1]].ProtocolEffect : null);
        if (protocolEffect != null)
            DrawDetailLine(null, Label(protocolEffect), x, width, ref y, bounds.Bottom);
    }

    private void DrawDetailLine(string? title, string value, int x, int width, ref int y, int bottom)
    {
        int lineHeight = (int)Math.Ceiling(Renderer.GetTextDimensions(title ?? value, 0).Y) + 2;
        string text = title == null ? value : title + "  " + value;
        foreach (string line in Renderer.GetFixedTextLines(text, 0, width))
        {
            if (y + lineHeight > bottom)
                break;

            DrawStringWithShadow(line, 0, new Vector2(x, y), Secondary);
            y += lineHeight;
        }
    }

    private static string CategoryName(string category) => category switch
    {
        "Building" => "Building".L10N("Client:TechTree:Building"),
        "Infantry" => "Infantry".L10N("Client:TechTree:Infantry"),
        "Aircraft" => "Air unit".L10N("Client:TechTree:Aircraft"),
        "Naval" => "Naval unit".L10N("Client:TechTree:Naval"),
        "License" => "License".L10N("Client:TechTree:License"),
        "Protocol" => "Protocol".L10N("Client:TechTree:Protocol"),
        "Superweapon" => "Superweapon".L10N("Client:TechTree:Superweapon"),
        _ => "Vehicle".L10N("Client:TechTree:Vehicle")
    };

    private void DrawChoice(Rectangle bounds, Target kind, int index, bool active, Point pointer, Color accent)
    {
        bool hover = bounds.Contains(pointer);
        FillRectangle(bounds, active ? Color.Lerp(Surface, accent, 0.22f) : hover ? Color.Lerp(Surface, accent, 0.12f) : Background);
        DrawRectangle(bounds, accent * (active ? 0.82f : hover ? 0.55f : 0.20f));
        if (active)
            FillRectangle(new Rectangle(bounds.X, bounds.Y, 2, bounds.Height), accent);

        targets.Add(new HitTarget(bounds, kind, index));
    }

    private void DrawScroll(Rectangle bounds, int offset, int shown, int total, int top)
    {
        if (total <= shown)
            return;

        int track = bounds.Height - top - 6;
        int thumb = Math.Max(12, track * shown / total);
        int y = bounds.Y + top + (track - thumb) * offset / (total - shown);
        FillRectangle(new Rectangle(bounds.Right - 5, bounds.Y + top, 2, track), Accent * 0.16f);
        FillRectangle(new Rectangle(bounds.Right - 5, y, 2, thumb), Accent * 0.72f);
    }

    private void DrawLabel(string text, int font, int x, int y, int width, Color color)
    {
        if (width > 0)
            DrawStringWithShadow(Renderer.GetStringWithLimitedWidth(text, font, width), font, new Vector2(x, y), color);
    }

    private void DrawIdentity(int slot, Rectangle bounds) =>
        DrawTexture(identities, new Rectangle(slot % 4 * 192, slot / 4 * 112, 192, 112), bounds, Color.White);

    private void DrawIcon(int slot, Rectangle bounds)
    {
        if (slot >= 0)
            DrawTexture(icons, new Rectangle(slot % 16 * 80, slot / 16 * 60, 80, 60), bounds, Color.White);
    }

    private Texture2D LoadAtlas(string name)
    {
        using var stream = TechTreeCatalog.OpenAsset(name);
        using var image = SixLabors.ImageSharp.Image.Load<Rgba32>(stream);
        var pixels = new Color[image.Width * image.Height];
        image.ProcessPixelRows(accessor =>
        {
            for (int y = 0; y < accessor.Height; y++)
            {
                var row = accessor.GetRowSpan(y);
                for (int x = 0; x < row.Length; x++)
                {
                    Rgba32 pixel = row[x];
                    pixels[y * image.Width + x] = Color.FromNonPremultiplied(pixel.R, pixel.G, pixel.B, pixel.A);
                }
            }
        });
        var texture = new Texture2D(WindowManager.GraphicsDevice, image.Width, image.Height);
        texture.SetData(pixels);

        return texture;
    }

    public override void Kill()
    {
        WindowManager.RenderResolutionChanged -= OnResolutionChanged;
        icons?.Dispose();
        identities?.Dispose();
        BackgroundTexture?.Dispose();
        base.Kill();
    }
}
