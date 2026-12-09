#nullable enable

using System;
using System.IO;
using System.Linq;
using System.Text.Json;

using ClientCore;
using ClientCore.I18N;
using ClientGUI;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Rampastring.Tools;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;

namespace DTAClient.DXGUI.Generic;

internal sealed class CreditsWindow(WindowManager windowManager, Action returnToExtras) : XNAWindow(windowManager)
{
    private const int ButtonWidth = UIDesignConstants.BUTTON_WIDTH_133;
    private static readonly CreditGroup[] Groups = (CreditGroup[])Enum.GetValues(typeof(CreditGroup));
    private static readonly CreditKind[] Kinds = [CreditKind.Public, CreditKind.Private, CreditKind.Other];
    private static readonly Color PublicColor = new(128, 210, 248);
    private static readonly Color PrivateColor = new(240, 170, 213);
    private static readonly Color NeutralColor = new(204, 218, 230);
    private static readonly Color MutedColor = new(155, 181, 203);
    private readonly bool chinese = Translation.Instance.LocaleCode.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
    private CreditsCatalog builtIn = null!;
    private CreditsCatalog catalog = null!;
    private XNAListBox contributors = null!;
    private XNAListBox items = null!;
    private XNAClientDropDown category = null!;
    private XNAClientDropDown assetKind = null!;
    private XNAClientButton back = null!;
    private XNAClientButton openLink = null!;
    private XNALabel title = null!;
    private XNALabel sectionLabel = null!;
    private XNALabel detailsLabel = null!;
    private XNALabel linkHost = null!;
    private XNALabel rankingNote = null!;

    public override void Initialize()
    {
        Name = nameof(CreditsWindow);
        builtIn = catalog = CreditsCatalog.ReadBuiltIn();
        title = AddCaption("lblCreditsTitle", Label("鸣谢名单", "Credits"), PublicColor);
        sectionLabel = AddCaption("lblCreditsContributors", Label("贡献者", "Contributors"), MutedColor);
        detailsLabel = AddCaption("lblCreditsDetails", Label("贡献内容", "Contributions"), MutedColor);
        linkHost = AddCaption("lblCreditsLinkHost", string.Empty, MutedColor);
        rankingNote = AddCaption("lblCreditsNote", Label("排名不分先后", "Listed in no particular order"), MutedColor);
        contributors = new ContributorListBox(WindowManager);
        AddList(contributors, "lbCreditsContributors", 24);
        items = new XNAListBox(WindowManager);
        AddList(items, "lbCreditsItems", 27);
        contributors.SelectedIndexChanged += (_, _) => ShowContributor();
        items.SelectedIndexChanged += (_, _) => UpdateLink();

        category = AddFilter("ddCreditsCategory", Label("全部类别", "All categories"));
        foreach (CreditGroup group in Groups)
            category.AddItem(GroupLabel(group));
        assetKind = AddFilter("ddCreditsKind", Label("全部贡献", "All contributions"));
        foreach (CreditKind kind in Kinds)
            assetKind.AddItem(KindLabel(kind), KindColor(kind));
        category.SelectedIndexChanged += (_, _) => ShowContributors();
        assetKind.SelectedIndexChanged += (_, _) => ShowContributors();

        back = AddButton("btnCreditsBack", Label("返回", "Back"), Close);
        openLink = AddButton("btnCreditsOpenLink", Label("打开链接", "Open link"), OpenSelectedLink);
        base.Initialize();
        BackgroundTexture = AssetLoader.CreateTexture(new Color(7, 18, 29), 1, 1);
        PanelBackgroundDrawMode = PanelBackgroundImageDrawMode.STRETCHED;
        UseWindowMotion(new Vector2(20, 0));
        Layout();
        WindowManager.RenderResolutionChanged += (_, _) =>
        {
            (Parent as DarkeningPanel)?.SetPositionAndSize();
            Layout();
            ShowContributors();
        };
    }

    public void Open()
    {
        XNAControl modal = Parent ?? this;
        WindowManager.RemoveControl(modal);
        WindowManager.AddControl(modal);
        WindowManager.ReorderControls();
        string path = CreditsCatalog.InstalledPath(ProgramConstants.GetBaseResourcePath());
        try
        {
            catalog = File.Exists(path) ? CreditsCatalog.Read(path) : builtIn;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            Logger.Log("Could not read the installed credits: " + ex.Message);
            catalog = builtIn;
        }
        Layout();
        ShowContributors();
        Enable();
        StartOpeningMotion();
    }

    private void Layout()
    {
        ClientRectangle = new Rectangle(0, 0, Math.Min(1020, WindowManager.RenderResolutionX - 32),
            Math.Min(646, WindowManager.RenderResolutionY - 32));
        WindowManager.CenterControlOnScreen(this);

        const int margin = 18;
        const int listTop = 111;
        int contributorWidth = Math.Min(320, (Width - margin * 3) * 37 / 100);
        int detailsX = contributorWidth + margin * 2;
        int detailsWidth = Width - detailsX - margin;
        int listHeight = Height - listTop - 54;

        title.ClientRectangle = new Rectangle(margin, 17, 200, 24);
        category.ClientRectangle = new Rectangle(margin, 51, contributorWidth, 23);
        assetKind.ClientRectangle = new Rectangle(detailsX, 51, Math.Min(230, detailsWidth), 23);
        sectionLabel.ClientRectangle = new Rectangle(margin, 90, contributorWidth, 21);
        detailsLabel.ClientRectangle = new Rectangle(detailsX, 90, detailsWidth, 21);
        contributors.ClientRectangle = new Rectangle(margin, listTop, contributorWidth, listHeight);
        items.ClientRectangle = new Rectangle(detailsX, listTop, detailsWidth, listHeight);
        openLink.ClientRectangle = new Rectangle(detailsX, Height - 38, ButtonWidth, 23);
        linkHost.ClientRectangle = new Rectangle(openLink.Right + 10, Height - 34, detailsWidth - ButtonWidth - 10, 21);
        rankingNote.ClientRectangle = new Rectangle(margin, Height - 34, contributorWidth, 21);
        back.ClientRectangle = new Rectangle(Width - margin - ButtonWidth, 17, ButtonWidth, 23);
    }

    private XNALabel AddCaption(string name, string text, Color color)
    {
        var caption = new XNALabel(WindowManager) { Name = name, Text = text, TextColor = color };
        AddChild(caption);
        return caption;
    }

    private void AddList(XNAListBox list, string name, int lineHeight)
    {
        list.Name = name;
        list.LineHeight = lineHeight;
        list.AllowMultiLineItems = true;
        list.TextBorderDistance = 10;
        list.BackgroundTexture = AssetLoader.CreateTexture(new Color(12, 28, 42), 1, 1);
        list.PanelBackgroundDrawMode = PanelBackgroundImageDrawMode.STRETCHED;
        AddChild(list);
    }

    private XNAClientDropDown AddFilter(string name, string firstItem)
    {
        var filter = new XNAClientDropDown(WindowManager) { Name = name };
        filter.AddItem(firstItem);
        filter.SelectedIndex = 0;
        AddChild(filter);
        return filter;
    }

    private XNAClientButton AddButton(string name, string text, Action click)
    {
        var button = new XNAClientButton(WindowManager) { Name = name, Text = text, Width = ButtonWidth, Height = 23 };
        button.LeftClick += (_, _) => click();
        AddChild(button);
        return button;
    }

    private bool MatchesKind(CreditItem item) => assetKind.SelectedIndex <= 0 || item.Kind == Kinds[assetKind.SelectedIndex - 1];

    private void ShowContributors()
    {
        var previous = contributors.SelectedItem?.Tag as CreditEntry;
        contributors.Clear();
        int selected = 0;
        foreach (CreditEntry entry in catalog.Entries)
        {
            if ((category.SelectedIndex > 0 && entry.Group != Groups[category.SelectedIndex - 1]) || !entry.Items.Any(MatchesKind))
                continue;
            if (entry == previous)
                selected = contributors.Items.Count;
            string name = LocalText(entry.Name, entry.NameEn);
            string? group = category.SelectedIndex <= 0 ? GroupLabel(entry.Group) : null;
            contributors.AddItem(new ContributorRow(name, group) { Tag = entry });
        }
        contributors.SelectedIndex = contributors.Items.Count == 0 ? -1 : selected;
        ShowContributor();
    }

    private void ShowContributor()
    {
        items.Clear();
        if (contributors.SelectedItem?.Tag is CreditEntry entry)
        {
            foreach (CreditItem item in entry.Items.Where(MatchesKind))
            {
                string text = LocalText(item.Zh, item.En);
                bool isLink = CreditsCatalog.TryGetWebLink(item.Url, out _);
                if (item.Kind != CreditKind.Other)
                    text = "[" + KindLabel(item.Kind) + "]  " + text;
                if (isLink)
                    text += "  [" + Label("链接", "Link") + "]";
                items.AddItem(new XNAListBoxItem(text, isLink && item.Kind == CreditKind.Other ? PublicColor : KindColor(item.Kind))
                {
                    Tag = item,
                    Selectable = isLink
                });
            }
        }
        else
        {
            items.AddItem(Label("此筛选下没有鸣谢条目。", "No credits match these filters."), MutedColor, false);
        }
        UpdateLink();
    }

    private Uri? SelectedLink => items.SelectedItem?.Tag is CreditItem item &&
        CreditsCatalog.TryGetWebLink(item.Url, out Uri? uri) ? uri : null;

    private void UpdateLink()
    {
        Uri? uri = SelectedLink;
        openLink.AllowClick = uri != null;
        linkHost.Text = uri == null ? string.Empty :
            Renderer.GetStringWithLimitedWidth(uri.IdnHost, linkHost.FontIndex, items.Width - ButtonWidth - 10);
    }

    private void OpenSelectedLink()
    {
        if (SelectedLink is Uri uri)
            ProcessLauncher.StartShellProcess(uri.AbsoluteUri);
    }

    private void Close() => CloseWithMotion(returnToExtras);

    public override void Update(GameTime gameTime)
    {
        if (Parent?.IsActive == true && Keyboard.PressedKeys.Contains(Keys.Escape))
            Close();
        base.Update(gameTime);
    }

    private string LocalText(string zh, string? en) => chinese || string.IsNullOrWhiteSpace(en) ? zh : en!;
    private string Label(string zh, string en) => chinese ? zh : en;

    private string GroupLabel(CreditGroup group) => group switch
    {
        CreditGroup.Team => Label("主要成员", "Core team"),
        CreditGroup.Supporters => Label("赞助者", "Supporters"),
        CreditGroup.Testing => Label("测试", "Playtesting"),
        CreditGroup.Voxels => Label("VXL 素材", "Voxel art"),
        CreditGroup.Sprites => Label("SHP 素材", "Sprite art"),
        CreditGroup.Maps => Label("地图", "Maps"),
        CreditGroup.Platforms => Label("平台与工具", "Platforms and tools"),
        _ => Label("其他贡献", "Other contributions")
    };

    private string KindLabel(CreditKind kind) => kind switch
    {
        CreditKind.Public => Label("公有素材", "Public asset"),
        CreditKind.Private => Label("私有素材", "Private asset"),
        _ => Label("其他或未知", "Other or unknown")
    };

    private static Color KindColor(CreditKind kind) => kind switch
    {
        CreditKind.Public => PublicColor,
        CreditKind.Private => PrivateColor,
        _ => NeutralColor
    };

    private sealed class ContributorRow(string name, string? group) : XNAListBoxItem(name)
    {
        public string? Group { get; } = group;
    }

    private sealed class ContributorListBox : XNAListBox
    {
        private const int GroupFont = 0;
        private static readonly Color NameColor = new(234, 245, 253);
        private static readonly Color SelectionColor = new(29, 63, 85);
        private static readonly Color SeparatorColor = new(25, 49, 66);

        public ContributorListBox(WindowManager windowManager) : base(windowManager)
        {
            FontIndex = 2;
        }

        protected override int GetListBoxItemLineCount(XNAListBoxItem item) =>
            base.GetListBoxItemLineCount(item) + (item is ContributorRow { Group: not null } ? 1 : 0);

        protected override void DrawListBoxItem(int index, int y)
        {
            var row = (ContributorRow)Items[index];
            int rowHeight = GetListBoxItemLineCount(row) * LineHeight;
            int rowWidth = Width - 2 - (EnableScrollbar && ScrollBar.IsDrawn() ? ScrollBar.Width : 0);
            if (index == SelectedIndex)
            {
                FillRectangle(new Rectangle(1, y, rowWidth, rowHeight), SelectionColor);
                FillRectangle(new Rectangle(1, y, 2, rowHeight), PublicColor);
            }
            else
            {
                FillRectangle(new Rectangle(TextBorderDistance, y + rowHeight - 1,
                    rowWidth - TextBorderDistance * 2, 1), SeparatorColor);
            }

            int namePadding = Renderer.GetSingleLineTextYPadding(FontIndex, LineHeight);
            foreach (string line in row.TextLines)
            {
                DrawStringWithShadow(line, FontIndex, new Vector2(TextBorderDistance, y + namePadding), NameColor);
                y += LineHeight;
            }

            if (row.Group is string group)
            {
                int groupPadding = Renderer.GetSingleLineTextYPadding(GroupFont, LineHeight);
                DrawStringWithShadow(group, GroupFont, new Vector2(TextBorderDistance, y + groupPadding - 2), MutedColor);
            }
        }
    }
}
