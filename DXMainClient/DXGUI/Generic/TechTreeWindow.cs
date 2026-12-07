#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using ClientCore;
using ClientCore.Extensions;
using ClientCore.I18N;
using ClientGUI;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Rampastring.Tools;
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
    private static readonly Color[] FactionColors =
        [new(94, 193, 253), new(255, 121, 111), new(211, 152, 250), new(122, 234, 187)];

    private readonly Action returnToExtras;
    private readonly List<HitTarget> targets = new();
    private TechTreeCatalog catalog = null!;
    private Texture2D icons = null!;
    private Texture2D identities = null!;
    private TechTreeOverview overview = null!;
    private XNAClientButton closeButton = null!;
    private XNAClientButton restoreButton = null!;
#if WINFORMS
    private XNAClientButton importButton = null!;
#endif
    private TechTreeCatalog builtInCatalog = null!;
    private Texture2D builtInIcons = null!;
    private Texture2D builtInIdentities = null!;
    private (DateTime Modified, long Length)? installedStamp;
    private bool importFailed;
    private int language;
    private int factionIndex;
    private int countryIndex;
    private int overviewCountry = -1;
    private bool overviewMode = true;
    private int tier = 1;
    private int branchIndex;
    private int branchScroll;
    private int gridScroll;
    private int unitIndex;
    private string[] branches = [];
    private TechTreeEntry[] tierEntries = [];
    private TechTreeEntry[] displayedEntries = [];
    private TechTreeOverview.Group[] overviewGroups = [];
    private Rectangle sourcePanel;
    private Rectangle unitPanel;

    private enum Target { Faction, Country, Tier, Branch, Unit, View, OverviewGroup, OverviewVariant }
    private readonly record struct HitTarget(Rectangle Bounds, Target Kind, int Index);

    public TechTreeWindow(WindowManager windowManager, Action returnToExtras) : base(windowManager)
    {
        this.returnToExtras = returnToExtras;
    }

    private static string InstalledPath => TechTreePackage.InstalledPath(ProgramConstants.GetBaseResourcePath());

    private TechTreeFaction Faction => catalog.Factions[factionIndex];
    private bool FactionAvailable => Faction.Countries.Length > 0;
    private TechTreeCountry Country => Faction.Countries[countryIndex];
    private Color Accent => FactionColors[factionIndex];
    private int Columns => Math.Max(1, (unitPanel.Width - Gap) / 114);
    private int Rows => Math.Max(1, (unitPanel.Height - Gap) / UnitRowHeight);
    private int VisibleSources => Math.Max(1, (sourcePanel.Height - 34) / SourceRowHeight);

    public override void Initialize()
    {
        Name = nameof(TechTreeWindow);
        builtInCatalog = catalog = TechTreeCatalog.Read();
        using (var stream = TechTreeCatalog.OpenAsset("icons.png"))
            builtInIcons = icons = LoadAtlas(stream);
        using (var stream = TechTreeCatalog.OpenAsset("identities.png"))
            builtInIdentities = identities = LoadAtlas(stream);
        string locale = Translation.Instance.LocaleCode;
        language = locale.StartsWith("zh-Hant", StringComparison.OrdinalIgnoreCase) ? 2
            : locale.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? 1 : 0;

        overview = new TechTreeOverview(WindowManager, language);
        overview.EntryActivated += OpenDetails;
        AddChild(overview);
        closeButton = new XNAClientButton(WindowManager)
        {
            Name = "btnTechTreeClose",
            ClientRectangle = new Rectangle(0, 0, UIDesignConstants.BUTTON_WIDTH_133, UIDesignConstants.BUTTON_HEIGHT),
            Text = "Back".L10N("Client:TechTree:Back")
        };
        closeButton.LeftClick += (_, _) => Close();
        AddChild(closeButton);
#if WINFORMS
        importButton = new XNAClientButton(WindowManager)
        {
            Name = "btnTechTreeImport",
            ClientRectangle = new Rectangle(0, 0, UIDesignConstants.BUTTON_WIDTH_133, UIDesignConstants.BUTTON_HEIGHT),
            Text = "Import tree".L10N("Client:TechTree:Import")
        };
        importButton.LeftClick += (_, _) => ImportPackage();
        AddChild(importButton);
#endif
        restoreButton = new XNAClientButton(WindowManager)
        {
            Name = "btnTechTreeRestore",
            ClientRectangle = new Rectangle(0, 0, UIDesignConstants.BUTTON_WIDTH_133, UIDesignConstants.BUTTON_HEIGHT),
            Text = "Restore default".L10N("Client:TechTree:Restore")
        };
        restoreButton.LeftClick += (_, _) => ConfirmRestore();
        AddChild(restoreButton);
        restoreButton.Visible = false;
        base.Initialize();
        BackgroundTexture = AssetLoader.CreateTexture(Background, 1, 1);
        PanelBackgroundDrawMode = PanelBackgroundImageDrawMode.STRETCHED;
        DrawBorders = false;
        Layout();
        UseWindowMotion(new Vector2(20, 0));
        SelectTier();
        UpdateOverview();
        WindowManager.RenderResolutionChanged += OnResolutionChanged;
    }

    public void Open()
    {
        XNAControl modal = Parent ?? this;
        WindowManager.RemoveControl(modal);
        WindowManager.AddControl(modal);
        WindowManager.ReorderControls();
        Layout();
        RefreshPackage();
        ShowOverview(true);
        Enable();
        StartOpeningMotion();
    }

#if WINFORMS
    private void ImportPackage()
    {
        using var dialog = new System.Windows.Forms.OpenFileDialog
        {
            Filter = "War of Dawn (*.wodtechtree)|*.wodtechtree",
            RestoreDirectory = true
        };
        if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK)
            return;

        try
        {
            var package = TechTreePackage.Read(dialog.FileName, builtInCatalog);
            ApplyPackage(package, install: true);
            installedStamp = GetInstalledStamp();
            importFailed = false;
        }
        catch (Exception ex) when (IsPackageError(ex))
        {
            Logger.Log("Could not import tech tree: " + ex);
            XNAMessageBox.Show(WindowManager, "Import failed".L10N("Client:TechTree:ImportFailed"),
                "The tech tree package could not be installed.".L10N("Client:TechTree:ImportFailedBody") + "\n" + ex.Message);
        }
    }
#endif

    private void ConfirmRestore()
    {
        var dialog = XNAMessageBox.ShowYesNoDialog(WindowManager,
            "Restore default".L10N("Client:TechTree:Restore"),
            "Remove the installed custom tech tree and show the built-in tree?".L10N("Client:TechTree:RestoreConfirm"));
        dialog.YesClickedAction = _ =>
        {
            try
            {
                File.Delete(InstalledPath);
                RefreshPackage();
            }
            catch (Exception ex) when (IsPackageError(ex))
            {
                Logger.Log("Could not remove custom tech tree: " + ex);
                XNAMessageBox.Show(WindowManager, "Restore default".L10N("Client:TechTree:Restore"), ex.Message);
            }
        };
    }

    private static (DateTime Modified, long Length)? GetInstalledStamp()
    {
        var info = new FileInfo(InstalledPath);
        return info.Exists ? (info.LastWriteTimeUtc, info.Length) : null;
    }

    private void RefreshPackage()
    {
        try
        {
            var stamp = GetInstalledStamp();
            if (stamp == installedStamp)
                return;

            installedStamp = stamp;
            importFailed = false;
            if (stamp == null)
                UseTree(builtInCatalog, builtInIcons, builtInIdentities);
            else
                ApplyPackage(TechTreePackage.Read(InstalledPath, builtInCatalog), install: false);
        }
        catch (Exception ex) when (IsPackageError(ex))
        {
            Logger.Log("Could not load installed tech tree: " + ex);
            importFailed = true;
            UseTree(builtInCatalog, builtInIcons, builtInIdentities);
        }
        restoreButton.Visible = installedStamp != null;
    }

    private static bool IsPackageError(Exception ex) => ex is IOException or InvalidDataException or UnauthorizedAccessException or
        System.Text.Json.JsonException or SixLabors.ImageSharp.ImageFormatException or NotSupportedException;

    private void ApplyPackage(TechTreePackage package, bool install)
    {
        Texture2D? newIcons = null;
        Texture2D? newIdentities = null;
        try
        {
            using var iconStream = new MemoryStream(package.Icons);
            using var identityStream = new MemoryStream(package.Identities);
            newIcons = LoadAtlas(iconStream);
            newIdentities = LoadAtlas(identityStream);
            if (install)
                package.Write(InstalledPath);
        }
        catch
        {
            newIcons?.Dispose();
            newIdentities?.Dispose();
            throw;
        }

        UseTree(package.Catalog, newIcons, newIdentities);
        restoreButton.Visible = true;
    }

    private void UseTree(TechTreeCatalog next, Texture2D nextIcons, Texture2D nextIdentities)
    {
        if (icons != builtInIcons)
            icons.Dispose();
        if (identities != builtInIdentities)
            identities.Dispose();

        catalog = next;
        icons = nextIcons;
        identities = nextIdentities;
        factionIndex = 0;
        countryIndex = 0;
        overviewCountry = -1;
        tier = 1;
        SelectTier();
        UpdateOverview();
        ShowOverview(overviewMode);
    }

    private void Close()
    {
        CloseWithMotion(returnToExtras);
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

        int nextButtonX = closeButton.X - UIDesignConstants.BUTTON_WIDTH_133 - Gap;
#if WINFORMS
        importButton.ClientRectangle = new Rectangle(nextButtonX, 14,
            UIDesignConstants.BUTTON_WIDTH_133, UIDesignConstants.BUTTON_HEIGHT);
        nextButtonX -= UIDesignConstants.BUTTON_WIDTH_133 + Gap;
#endif
        restoreButton.ClientRectangle = new Rectangle(nextButtonX, 14,
            UIDesignConstants.BUTTON_WIDTH_133, UIDesignConstants.BUTTON_HEIGHT);

        int bodyX = RailWidth + 30;
        int bodyWidth = Width - bodyX - 16;
        int sourceWidth = Math.Min(208, bodyWidth / 3);
        int bodyHeight = Math.Max(128, Height - 306);
        sourcePanel = new Rectangle(bodyX, 170, sourceWidth, bodyHeight);
        unitPanel = new Rectangle(sourcePanel.Right + 10, 170, bodyWidth - sourceWidth - 10, bodyHeight);
        overview.SetViewport(new Rectangle(bodyX, 170, bodyWidth, bodyHeight));
        ClampScroll();
    }

    private int RailWidth => Math.Min(204, Width / 4);
    private string Label(string[] names) => names[language];
    private string ObjectName(string id) => Label(catalog.Objects[id].Names);
    private static string WholeFactionLabel => "All subfactions".L10N("Client:TechTree:AllSubfactions");

    private void UpdateOverview()
    {
        overview.SetScope(catalog, icons, identities, Faction, overviewCountry, Accent);
        overviewGroups = overview.Groups.ToArray();
    }

    private void ShowOverview(bool active)
    {
        overviewMode = active;
        if (overviewMode && FactionAvailable)
            overview.Enable();
        else
            overview.Disable();
    }

    private void SelectTier()
    {
        IEnumerable<TechTreeEntry> entries = FactionAvailable ? Country.Entries : [];
        tierEntries = entries.Where(entry => entry.Tier == tier)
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
        if (overviewMode || !FactionAvailable)
            return;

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
                    overviewCountry = -1;
                    SelectTier();
                    UpdateOverview();
                    ShowOverview(overviewMode);
                    break;
                case Target.Country:
                    overviewCountry = target.Index;
                    if (target.Index >= 0)
                    {
                        countryIndex = target.Index;
                        SelectTier();
                    }

                    UpdateOverview();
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
                    OpenDetails(displayedEntries[unitIndex]);
                    break;
                case Target.View:
                    ShowOverview(target.Index == 0);
                    break;
                case Target.OverviewGroup:
                    overview.JumpTo((TechTreeOverview.Group)target.Index);
                    break;
                case Target.OverviewVariant:
                    overview.SelectVariant(target.Index);
                    break;
            }

            e.Handled = true;
            return;
        }
    }

    private void OpenDetails(TechTreeEntry entry)
    {
        var details = new TechTreeDetailsWindow(WindowManager, catalog.Objects[entry.Id], language, icons, Cursor.Location);
        DarkeningPanel.AddAndInitializeWithControl(WindowManager, details);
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
        if (importFailed || catalog != builtInCatalog)
        {
            string status = importFailed ? "Custom tree unavailable".L10N("Client:TechTree:InvalidCustom")
                : "Custom tree active".L10N("Client:TechTree:CustomActive");
            DrawStringWithShadow(status, 0, new Vector2(146, 18), Secondary);
        }
        FillRectangle(new Rectangle(16, 47, Width - 32, 1), Accent * 0.38f);
        DrawNavigation(pointer);
        DrawFactionBanner();
        if (!FactionAvailable)
        {
            DrawUnavailable();
            return;
        }

        DrawViewSwitcher(pointer);
        if (overviewMode)
        {
            DrawOverviewGroups(pointer);
        }
        else
        {
            DrawTiers(pointer);
            DrawSources(pointer);
            DrawUnits(pointer);
        }

        DrawDetails(pointer);
    }

    private void DrawViewSwitcher(Point pointer)
    {
        int x = sourcePanel.X;
        int width = Math.Min(132, (closeButton.X - x - 16) / 2);
        var overviewBounds = new Rectangle(x, 10, width, 30);
        var unlockBounds = new Rectangle(overviewBounds.Right + Gap, 10, width, 30);
        DrawChoice(overviewBounds, Target.View, 0, overviewMode, pointer, Accent);
        DrawChoice(unlockBounds, Target.View, 1, !overviewMode, pointer, Accent);
        DrawTabLabel("Overview".L10N("Client:TechTree:Overview"), overviewBounds);
        DrawTabLabel("By unlock".L10N("Client:TechTree:ByUnlock"), unlockBounds);
    }

    private void DrawNavigation(Point pointer)
    {
        const int top = 67;
        const int factionStep = 55;
        FillRectangle(new Rectangle(16, 58, RailWidth, Height - 74), Surface);
        for (int i = 0; i < catalog.Factions.Length; i++)
        {
            TechTreeFaction faction = catalog.Factions[i];
            var bounds = new Rectangle(24, top + i * factionStep, RailWidth - 16, 50);
            DrawChoice(bounds, Target.Faction, i, factionIndex == i, pointer, FactionColors[i]);
            DrawIdentity(faction.Logo, new Rectangle(bounds.X + 2, bounds.Y + 4, 71, 42));
            DrawLabel(Label(faction.Names), 0, bounds.X + 75, bounds.Y + 17, bounds.Width - 80, PrimaryText);
        }

        if (!FactionAvailable)
            return;

        int headingY = top + catalog.Factions.Length * factionStep + 12;
        DrawStringWithShadow("Subfactions".L10N("Client:TechTree:Subfactions"), 0, new Vector2(24, headingY), Secondary);
        int y = headingY + 23;
        if (overviewMode)
        {
            var bounds = new Rectangle(24, y, RailWidth - 16, 40);
            DrawChoice(bounds, Target.Country, -1, overviewCountry < 0, pointer, Accent);
            DrawTabLabel(WholeFactionLabel, bounds);
            y += 45;
        }

        for (int i = 0; i < Faction.Countries.Length; i++)
        {
            TechTreeCountry country = Faction.Countries[i];
            var bounds = new Rectangle(24, y + i * 51, RailWidth - 16, 46);
            DrawChoice(bounds, Target.Country, i, (overviewMode ? overviewCountry : countryIndex) == i, pointer, Accent);
            DrawIdentity(country.Flag, new Rectangle(bounds.X + 4, bounds.Y + 6, 60, 35));
            DrawLabel(Label(country.Names), 0, bounds.X + 66, bounds.Y + 14, bounds.Width - 68, PrimaryText);
        }
    }

    private void DrawFactionBanner()
    {
        int x = sourcePanel.X;
        int totalWidth = unitPanel.Right - x;
        var banner = new Rectangle(x, 58, totalWidth, 63);
        FillRectangle(banner, Surface);
        FillRectangle(new Rectangle(x, banner.Y, 3, banner.Height), Accent);
        DrawIdentity(Faction.Logo, new Rectangle(x + 8, 61, 92, 54));
        if (!FactionAvailable)
        {
            DrawLabel(Label(Faction.Names), 1, x + 111, 78, banner.Width - 124, PrimaryText);
        }
        else if (overviewMode && overviewCountry < 0)
        {
            DrawLabel(Label(Faction.Names), 1, x + 111, 71, banner.Width - 124, PrimaryText);
            DrawLabel(WholeFactionLabel, 0, x + 111, 94, banner.Width - 124, Secondary);
        }
        else
        {
            DrawIdentity(Country.Flag, new Rectangle(x + 105, 65, 88, 51));
            DrawLabel(Label(Country.Names), 1, x + 203, 71, banner.Width - 216, PrimaryText);
            DrawLabel(Label(Faction.Names), 0, x + 203, 94, banner.Width - 216, Secondary);
        }
    }

    private void DrawUnavailable()
    {
        var bounds = new Rectangle(sourcePanel.X, 130, unitPanel.Right - sourcePanel.X, Height - 146);
        FillRectangle(bounds, Surface);
        string status = "Not yet available".L10N("Client:TechTree:NotAvailable");
        Vector2 size = Renderer.GetTextDimensions(status, 1);
        DrawStringWithShadow(status, 1,
            new Vector2(bounds.Center.X - size.X / 2, bounds.Center.Y - size.Y / 2), Accent);
    }

    private void DrawTiers(Point pointer)
    {
        int x = sourcePanel.X;
        int totalWidth = unitPanel.Right - x;
        int tabWidth = (totalWidth - Gap * 3) / 4;
        for (int i = 1; i <= 4; i++)
        {
            string label = i == 4 ? "Infiltration".L10N("Client:TechTree:Infiltration") : "T" + i;
            var bounds = new Rectangle(x + (i - 1) * (tabWidth + Gap), 130, tabWidth, 32);
            DrawChoice(bounds, Target.Tier, i, tier == i, pointer, Accent);
            DrawTabLabel(label, bounds);
        }
    }

    private void DrawOverviewGroups(Point pointer)
    {
        int x = overview.X;
        int width = overview.Width;
        for (int i = 0; i < overviewGroups.Length; i++)
        {
            TechTreeOverview.Group group = overviewGroups[i];
            int left = x + i * width / overviewGroups.Length;
            int right = x + (i + 1) * width / overviewGroups.Length;
            var bounds = new Rectangle(left, 130, right - left - 4, 32);
            DrawChoice(bounds, Target.OverviewGroup, (int)group, false, pointer, Accent);
            DrawTabLabel(TechTreeOverview.GroupName(group), bounds);
        }
    }

    private void DrawTabLabel(string label, Rectangle bounds)
    {
        int textWidth = (int)Renderer.GetTextDimensions(label, 0).X;
        int y = bounds.Y + (bounds.Height - (int)Renderer.GetTextDimensions(label, 0).Y) / 2;
        DrawLabel(label, 0, bounds.X + Math.Max(5, (bounds.Width - textWidth) / 2), y, bounds.Width - 10, PrimaryText);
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

    private void DrawDetails(Point pointer)
    {
        var bounds = new Rectangle(sourcePanel.X, sourcePanel.Bottom + 10, unitPanel.Right - sourcePanel.X,
            Height - sourcePanel.Bottom - 26);
        FillRectangle(bounds, Surface);
        TechTreeOverview.Variant? variant = overviewMode ? overview.Selection : null;
        TechTreeEntry? entry = overviewMode ? variant?.Entry : displayedEntries.Length == 0 ? null : displayedEntries[unitIndex];
        if (entry == null)
            return;

        TechTreeObject unit = catalog.Objects[entry.Id];
        DrawIcon(unit.Icon, new Rectangle(bounds.X + 3, bounds.Y + 7, 80, 60));
        int x = bounds.X + 88;
        int width = bounds.Width - 99;
        string title = Label(unit.Names) + "  ·  " + CategoryName(unit.Category);
        int flagsWidth = 0;
        if (variant.HasValue && overviewCountry < 0)
        {
            title += "  ·  " + Label(variant.Value.Country.Names);
            flagsWidth = DrawDetailFlags(bounds, pointer);
        }

        DrawLabel(title, 1, x, bounds.Y + 9, width - flagsWidth, PrimaryText);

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
            (!overviewMode && branchIndex > 0 ? catalog.Objects[branches[branchIndex - 1]].ProtocolEffect : null);
        if (protocolEffect != null)
            DrawDetailLine(null, Label(protocolEffect), x, width, ref y, bounds.Bottom);
    }

    private int DrawDetailFlags(Rectangle bounds, Point pointer)
    {
        IReadOnlyList<TechTreeOverview.Variant> variants = overview.SelectionVariants;
        const int width = 40;
        for (int i = 0; i < variants.Count; i++)
        {
            var flag = new Rectangle(bounds.Right - 6 - (variants.Count - i) * (width + 3), bounds.Y + 5, width, 25);
            DrawChoice(flag, Target.OverviewVariant, i, overview.SelectedVariant == i, pointer, Accent);
            DrawIdentity(variants[i].Country.Flag, flag);
        }

        return variants.Count * (width + 3);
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

    private Texture2D LoadAtlas(Stream stream)
    {
        var decoder = new SixLabors.ImageSharp.Formats.Png.PngDecoder();
        using var image = SixLabors.ImageSharp.Image.Load<Rgba32>(stream, decoder);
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
        if (icons != builtInIcons)
            icons?.Dispose();
        if (identities != builtInIdentities)
            identities?.Dispose();
        builtInIcons?.Dispose();
        builtInIdentities?.Dispose();
        BackgroundTexture?.Dispose();
        base.Kill();
    }
}
