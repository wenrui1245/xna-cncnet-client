#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;

using ClientCore.Extensions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;

namespace DTAClient.DXGUI.Generic;

internal sealed class TechTreeOverview : XNAControl
{
    private const int Gap = 10;
    private const int HeaderHeight = 32;
    private const int TileHeight = 88;
    private static readonly Color BoardColor = new(7, 20, 29);
    private static readonly Color PlateColor = new(14, 32, 43);
    private static readonly Color TileColor = new(17, 41, 54);
    private static readonly Color Ink = new(222, 239, 246);
    private static readonly Color[] TierColors =
        [new(106, 216, 210), new(138, 187, 255), new(255, 207, 123), new(221, 157, 244)];

    private TechTreeCatalog catalog = null!;
    private Texture2D icons = null!;
    private Texture2D identities = null!;
    private readonly int language;
    private readonly OverviewBoard board;
    private readonly XNAScrollBar scrollBar;
    private Section[] sections = [];
    private Card? selectedCard;
    private int selectedVariant;
    private int factionCountryCount;
    private bool wholeFaction;
    private Color accent;

    internal enum Group { Buildings, Defenses, Infantry, Vehicles, Aircraft, Navy, Protocols, Superweapons, Infiltration }
    internal readonly record struct Variant(TechTreeCountry Country, TechTreeEntry Entry);
    private sealed record Card(TechTreeObject Item, Variant[] Variants);
    private sealed record Section(Group Group, Card[] Cards)
    {
        public Rectangle Bounds { get; set; }
        public int Columns { get; set; }
    }

    public TechTreeOverview(WindowManager manager, int language)
        : base(manager)
    {
        this.language = language;
        Name = nameof(TechTreeOverview);
        DrawMode = ControlDrawMode.UNIQUE_RENDER_TARGET;
        board = new OverviewBoard(manager, this);
        scrollBar = new XNAScrollBar(manager);
    }

    public event Action<TechTreeEntry>? EntryActivated;

    public IReadOnlyList<Variant> SelectionVariants => selectedCard?.Variants ?? [];
    public int SelectedVariant => selectedVariant;
    public Variant? Selection => selectedCard?.Variants[selectedVariant];
    public IEnumerable<Group> Groups => sections.Select(section => section.Group);

    public override void Initialize()
    {
        base.Initialize();
        AddChild(board);
        AddChild(scrollBar);
        scrollBar.Scrolled += (_, _) => ScrollTo(scrollBar.ViewTop);
    }

    public void SetScope(TechTreeCatalog catalog, Texture2D icons, Texture2D identities,
        TechTreeFaction faction, int country, Color factionAccent)
    {
        this.catalog = catalog;
        this.icons = icons;
        this.identities = identities;
        accent = factionAccent;
        factionCountryCount = faction.Countries.Length;
        wholeFaction = country < 0;
        IEnumerable<TechTreeCountry> countries = wholeFaction ? faction.Countries : [faction.Countries[country]];

        sections = countries.SelectMany(current => current.Entries.Select(entry => new Variant(current, entry)))
            .GroupBy(item => item.Entry.Id)
            .Select(group => new Card(catalog.Objects[group.Key], group.ToArray()))
            .GroupBy(SectionFor)
            .OrderBy(group => group.Key)
            .Select(group => new Section(group.Key, group.OrderBy(card => card.Variants.Min(variant => variant.Entry.Tier))
                .ThenBy(card => card.Item.Names[language], StringComparer.CurrentCulture)
                .ThenBy(card => card.Variants[0].Entry.Id, StringComparer.Ordinal).ToArray()))
            .ToArray();
        selectedCard = sections.FirstOrDefault()?.Cards.FirstOrDefault();
        selectedVariant = 0;
        LayoutBoard();
        ScrollTo(0);
    }

    public void SetViewport(Rectangle bounds)
    {
        ClientRectangle = bounds;
        LayoutBoard();
    }

    public void SelectVariant(int index) => selectedVariant = index;

    public void JumpTo(Group group)
    {
        Section? section = sections.FirstOrDefault(section => section.Group == group);
        if (section != null)
            ScrollTo(section.Bounds.Y - Gap);
    }

    public override void OnMouseScrolled(InputEventArgs e)
    {
        ScrollTo(-board.Y - Cursor.ScrollWheelValue * 24);
        e.Handled = true;
    }

    private static Group SectionFor(Card card)
    {
        if (card.Variants.All(variant => variant.Entry.Tier == 4))
            return Group.Infiltration;

        return card.Item.Category switch
        {
            "Building" => card.Item.IsDefense ? Group.Defenses : Group.Buildings,
            "Infantry" => Group.Infantry,
            "Aircraft" => Group.Aircraft,
            "Naval" => Group.Navy,
            "Protocol" or "License" => Group.Protocols,
            "Superweapon" => Group.Superweapons,
            _ => Group.Vehicles
        };
    }

    private void LayoutBoard()
    {
        if (!Initialized)
            return;

        int scrollWidth = scrollBar.ScrollWidth;
        int width = Math.Max(1, Width - scrollWidth);
        int columns = width >= 500 ? 2 : 1;
        int sectionWidth = Math.Max(1, (width - Gap * (columns + 1)) / columns);
        var bottoms = new int[columns];
        foreach (Section section in sections)
        {
            int column = columns == 2 && bottoms[1] < bottoms[0] ? 1 : 0;
            section.Columns = Math.Max(1, (sectionWidth - Gap) / 81);
            int rows = (section.Cards.Length + section.Columns - 1) / section.Columns;
            int sectionHeight = HeaderHeight + rows * TileHeight + Gap;
            section.Bounds = new Rectangle(Gap + column * (sectionWidth + Gap), bottoms[column] + Gap, sectionWidth, sectionHeight);
            bottoms[column] = section.Bounds.Bottom;
        }

        board.ClientRectangle = new Rectangle(0, board.Y, width, Math.Max(Height, bottoms.Max() + Gap));
        scrollBar.Length = board.Height;
        scrollBar.DisplayedPixelCount = Height;
        scrollBar.ClientRectangle = new Rectangle(width, 0, scrollWidth, Height);
        scrollBar.Refresh();
        ScrollTo(-board.Y);
        bool scrollable = board.Height > Height;
        scrollBar.Visible = scrollable;
        scrollBar.Enabled = scrollable;
    }

    private void ScrollTo(int offset)
    {
        int position = Math.Max(0, Math.Min(offset, board.Height - Height));
        board.Y = -position;
        scrollBar.RefreshButtonY(position);
    }

    private static Rectangle CardBounds(Section section, int index)
    {
        int cell = (section.Bounds.Width - Gap) / section.Columns;
        return new Rectangle(section.Bounds.X + Gap / 2 + index % section.Columns * cell,
            section.Bounds.Y + HeaderHeight + index / section.Columns * TileHeight, cell - 4, TileHeight - 4);
    }

    public static string GroupName(Group group) => group switch
    {
        Group.Buildings => "Structures".L10N("Client:TechTree:OverviewBuildings"),
        Group.Defenses => "Defenses".L10N("Client:TechTree:OverviewDefenses"),
        Group.Infantry => "Infantry".L10N("Client:TechTree:Infantry"),
        Group.Vehicles => "Vehicles".L10N("Client:TechTree:OverviewVehicles"),
        Group.Aircraft => "Aircraft".L10N("Client:TechTree:OverviewAircraft"),
        Group.Navy => "Navy".L10N("Client:TechTree:OverviewNavy"),
        Group.Protocols => "Protocol".L10N("Client:TechTree:Protocol"),
        Group.Superweapons => "Superweapon".L10N("Client:TechTree:Superweapon"),
        _ => "Infiltration".L10N("Client:TechTree:Infiltration")
    };

    private sealed class OverviewBoard(WindowManager manager, TechTreeOverview view) : XNAControl(manager)
    {
        public override void Draw(GameTime gameTime)
        {
            var visible = new Rectangle(0, -Y, Width, view.Height);
            Point pointer = IsActive ? GetCursorPoint() : new Point(-1, -1);
            FillRectangle(visible, BoardColor);
            foreach (Section section in view.sections)
            {
                Rectangle bounds = section.Bounds;
                if (!visible.Intersects(bounds))
                    continue;

                FillRectangle(bounds, PlateColor);
                FillRectangle(new Rectangle(bounds.X, bounds.Y, bounds.Width, 2), view.accent * 0.55f);
                FillRectangle(new Rectangle(bounds.X + 8, bounds.Y + 10, 3, 14), view.accent);
                DrawStringWithShadow(GroupName(section.Group), 0, new Vector2(bounds.X + 16, bounds.Y + 8), Ink);
                for (int i = 0; i < section.Cards.Length; i++)
                {
                    Rectangle cardBounds = CardBounds(section, i);
                    if (visible.Intersects(cardBounds))
                        DrawCard(section.Cards[i], cardBounds, pointer);
                }
            }

            base.Draw(gameTime);
        }

        private void DrawCard(Card card, Rectangle bounds, Point pointer)
        {
            bool selected = card == view.selectedCard;
            bool hovered = bounds.Contains(pointer);
            int tier = card.Variants.Min(variant => variant.Entry.Tier);
            Color tierColor = TierColors[tier - 1];
            bool showFlags = view.wholeFaction && card.Variants.Length < view.factionCountryCount;
            FillRectangle(bounds, selected ? Color.Lerp(TileColor, view.accent, 0.24f) :
                hovered ? Color.Lerp(TileColor, view.accent, 0.12f) : TileColor);
            DrawRectangle(bounds, selected || hovered ? view.accent * 0.85f : view.accent * 0.18f);
            FillRectangle(new Rectangle(bounds.X + 3, bounds.Y + 4, 2, 13), tierColor);
            string tierName = tier == 4 ? "Infiltration".L10N("Client:TechTree:Infiltration") : "T" + tier;
            int tierWidth = bounds.Width - 12 - (showFlags ? card.Variants.Length * 21 : 0);
            DrawStringWithShadow(Renderer.GetStringWithLimitedWidth(tierName, 0, tierWidth), 0,
                new Vector2(bounds.X + 8, bounds.Y + 2), tierColor);

            if (showFlags)
            {
                int x = bounds.Right - 4;
                for (int i = card.Variants.Length - 1; i >= 0; i--)
                {
                    int flag = card.Variants[i].Country.Flag;
                    x -= 21;
                    DrawTexture(view.identities, new Rectangle(flag % 4 * 192 + 19, flag / 4 * 112 + 18, 154, 76),
                        new Rectangle(x + 1, bounds.Y + 5, 19, 9), Color.White);
                }
            }

            int slot = card.Item.Icon;
            if (slot >= 0)
            {
                DrawTexture(view.icons, new Rectangle(slot % 16 * 80, slot / 16 * 60, 80, 60),
                    new Rectangle(bounds.Center.X - 35, bounds.Y + 14, 70, 53), Color.White);
            }

            string label = Renderer.GetStringWithLimitedWidth(card.Item.Names[view.language], 0, bounds.Width - 8);
            int width = (int)Renderer.GetTextDimensions(label, 0).X;
            DrawStringWithShadow(label, 0, new Vector2(bounds.Center.X - width / 2, bounds.Y + 64), Ink);
        }

        public override void OnLeftClick(InputEventArgs e)
        {
            Point pointer = GetCursorPoint();
            foreach (Section section in view.sections)
            {
                if (!section.Bounds.Contains(pointer))
                    continue;

                for (int i = 0; i < section.Cards.Length; i++)
                {
                    if (!CardBounds(section, i).Contains(pointer))
                        continue;

                    view.selectedCard = section.Cards[i];
                    view.selectedVariant = 0;
                    view.EntryActivated?.Invoke(view.selectedCard.Variants[0].Entry);
                    break;
                }

                break;
            }

            e.Handled = true;
        }
    }
}
