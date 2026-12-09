#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

using ClientCore;
using ClientCore.Achievements;
using ClientCore.Extensions;
using ClientCore.I18N;
using ClientCore.Launch;

using ClientGUI;

using DTAClient.Online;

using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

using Rampastring.Tools;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;

namespace DTAClient.DXGUI.Generic
{
    public sealed class AchievementsWindow : XNAWindow
    {
        private AchievementManager manager;
        private readonly AchievementCatalog catalog;
        private AchievementManager? gameManager;
        private string cloudMessage = string.Empty;
        private readonly AchievementNotification notification;
        private readonly XNAListBox list;
        private readonly XNALabel summary;
        private readonly XNAPanel icon;
        private readonly XNATextBlock achievementName;
        private readonly XNATextBlock description;
        private readonly XNALabel status;
        private readonly XNAProgressBar progressBar;
        private readonly XNALabel progress;
        private readonly XNALabel bestRecord;
        private readonly XNALabel completedAt;
        private readonly XNATextBlock footer;
        private readonly XNAClientButton refresh;
        private IReadOnlyList<AchievementState> displayedStates = Array.Empty<AchievementState>();
        private Action? returnAction;
        private AchievementGameSession? gameSession;
        private readonly object gameSync = new object();
        private bool refreshing;
#if WINFORMS
        private readonly AchievementDesktopNotification desktopNotification = new();
        private System.Threading.Timer? desktopPoll;
#endif

        public AchievementsWindow(WindowManager windowManager) : base(windowManager)
        {
            catalog = LoadCatalog();
            manager = AccountAchievements.CreateManager(catalog);
            notification = new AchievementNotification(windowManager, () => Open());
            list = new XNAListBox(windowManager);
            summary = new XNALabel(windowManager);
            icon = new XNAPanel(windowManager);
            achievementName = new XNATextBlock(windowManager);
            description = new XNATextBlock(windowManager);
            status = new XNALabel(windowManager);
            progressBar = new XNAProgressBar(windowManager);
            progress = new XNALabel(windowManager);
            bestRecord = new XNALabel(windowManager);
            completedAt = new XNALabel(windowManager);
            footer = new XNATextBlock(windowManager);
            refresh = new XNAClientButton(windowManager);
        }

        public bool FeatureEnabled => manager.Enabled;

        private static AchievementCatalog LoadCatalog()
        {
            try
            {
                return AccountAchievements.LoadCatalog();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
            {
                Logger.Log("Achievements: could not load Achievements.ini (" + ex.GetType().Name + ").");

                return AchievementCatalog.Disabled;
            }
        }

        public override void Initialize()
        {
            Name = nameof(AchievementsWindow);
            ClientRectangle = new Rectangle(0, 0, 700, 480);

            var title = new XNALabel(WindowManager)
            {
                Name = "lblAchievementsTitle",
                ClientRectangle = new Rectangle(16, 14, 0, 0),
                FontIndex = 1,
                Text = "Achievements".L10N("Client:Achievements:Title")
            };
            summary.Name = nameof(summary);
            list.Name = nameof(list);
            icon.Name = nameof(icon);
            achievementName.Name = nameof(achievementName);
            description.Name = nameof(description);
            status.Name = nameof(status);
            progressBar.Name = nameof(progressBar);
            progress.Name = nameof(progress);
            bestRecord.Name = nameof(bestRecord);
            completedAt.Name = nameof(completedAt);
            footer.Name = nameof(footer);
            refresh.Name = nameof(refresh);
            summary.ClientRectangle = new Rectangle(16, 44, 0, 0);
            list.ClientRectangle = new Rectangle(16, 76, 260, 300);
            list.AllowKeyboardInput = true;
            list.SelectedIndexChanged += (_, _) => ShowSelectedAchievement();

            var details = new XNAPanel(WindowManager)
            {
                Name = "panelAchievementDetails",
                ClientRectangle = new Rectangle(292, 76, 392, 300)
            };
            icon.ClientRectangle = new Rectangle(16, 16, 64, 64);
            icon.PanelBackgroundDrawMode = PanelBackgroundImageDrawMode.CENTERED;
            achievementName.ClientRectangle = new Rectangle(96, 16, 280, 64);
            achievementName.FontIndex = 1;
            achievementName.DrawBorders = false;
            description.ClientRectangle = new Rectangle(16, 96, 360, 80);
            description.DrawBorders = false;
            status.ClientRectangle = new Rectangle(16, 188, 0, 0);
            progressBar.ClientRectangle = new Rectangle(16, 216, 360, 12);
            progressBar.Maximum = 1000;
            progress.ClientRectangle = new Rectangle(16, 240, 0, 0);
            bestRecord.ClientRectangle = new Rectangle(16, 260, 0, 0);
            completedAt.ClientRectangle = new Rectangle(16, 280, 0, 0);
            footer.ClientRectangle = new Rectangle(16, 392, 668, 36);
            footer.DrawBorders = false;
            refresh.ClientRectangle = new Rectangle(16, 441, UIDesignConstants.BUTTON_WIDTH_160, UIDesignConstants.BUTTON_HEIGHT);
            refresh.Text = "Refresh".L10N("Client:Achievements:Refresh");
            refresh.LeftClick += (_, _) => RefreshRecords();

            var close = new XNAClientButton(WindowManager)
            {
                Name = "btnAchievementsClose",
                ClientRectangle = new Rectangle(524, 441, UIDesignConstants.BUTTON_WIDTH_160, UIDesignConstants.BUTTON_HEIGHT),
                Text = "Close".L10N("Client:Achievements:Close")
            };
            close.LeftClick += (_, _) => Close();

            foreach (XNAControl control in new XNAControl[] { icon, achievementName, description, status, progressBar, progress, bestRecord, completedAt })
                details.AddChild(control);

            foreach (XNAControl control in new XNAControl[] { title, summary, list, details, footer, refresh, close })
                AddChild(control);

            base.Initialize();
            WindowManager.CenterControlOnScreen(this);
            WindowManager.AddAndInitializeControl(notification);
            GameSessionManager.GameStarting += GameStarting;
#if WINFORMS
            GameSessionManager.GameStarted += StartDesktopNotifications;
#endif
            GameSessionManager.GameExited += GameExited;
            AccountSession.SessionChanged += AccountChanged;
        }

        private void AccountChanged(object? sender, EventArgs e)
        {
            if (!catalog.CloudSync)
                return;

            lock (gameSync)
            {
                gameSession = null;
                gameManager = null;
#if WINFORMS
                StopDesktopPolling();
                desktopNotification.Clear();
#endif
                manager = AccountAchievements.CreateManager(catalog);
            }

            cloudMessage = string.Empty;
            refreshing = false;
            notification.Disable();
            Populate();
            RefreshRecords();
        }

        public void Open(Action? onReturn = null)
        {
            returnAction = onReturn;

            // Notifications can open this window above an active lobby. Preserve normal
            // modal ordering so dialogs created afterwards can still appear above it.
            XNAControl modal = Parent ?? this;
            WindowManager.RemoveControl(modal);
            WindowManager.AddControl(modal);
            WindowManager.ReorderControls();

            WindowManager.CenterControlOnScreen(this);
            Enable();
            Populate();
            RefreshRecords();
        }

        private void Close()
        {
            Disable();
            Action? action = returnAction;
            returnAction = null;
            action?.Invoke();
        }

        private void RefreshRecords()
        {
            if (refreshing)
                return;

            refreshing = true;
            refresh.Enabled = false;
            AchievementManager current = manager;
            int accountId = AccountSession.AccountId;
            string token = AccountSession.Token;
            _ = Task.Run(() =>
            {
                current.Refresh();
                string message = SyncCloud(current, accountId, token);
                WindowManager.AddCallback(new Action(() =>
                {
                    if (Killed || !ReferenceEquals(current, manager))
                        return;

                    refreshing = false;
                    refresh.Enabled = true;
                    cloudMessage = message;
                    Populate();
                }), null);
            });
        }

        private string SyncCloud(AchievementManager current, int accountId, string token)
        {
            if (!catalog.CloudSync)
                return string.Empty;

            if (accountId <= 0 || string.IsNullOrEmpty(token))
                return "Log in to a registered account to save achievements to the cloud.".L10N("Client:Achievements:CloudLogin");

            return AccountAchievements.Sync(current, accountId, token)
                ? "Achievements synced to your account. They will follow you to another computer.".L10N("Client:Achievements:CloudSynced")
                : "Cloud sync is unavailable. Local progress is saved; reopen this page or log in again to retry.".L10N("Client:Achievements:CloudPending");
        }

        private void GameStarting(LaunchRequest request)
        {
            bool recordThisLaunch = AccountAchievements.ConfigureCurrentLaunch(request);
            if (FeatureEnabled)
            {
                lock (gameSync)
                {
                    gameManager = manager;
                    gameSession = recordThisLaunch ? manager.BeginGame() : null;
                }
            }

            notification.Disable();
        }

#if WINFORMS
        private void StartDesktopNotifications()
        {
            lock (gameSync)
            {
                StopDesktopPolling();
                if (gameManager is not { } current || gameSession is not { } session || !GameSessionManager.IsGameRunning)
                    return;

                string title = "Achievement unlocked".L10N("Client:Achievements:UnlockedNotification");
                var names = current.Snapshot.States.ToDictionary(state => state.Definition.Id, state => GetName(state.Definition));
                desktopPoll = new System.Threading.Timer(_ => PollDesktopNotifications(current, session, title, names),
                    null, 650, 650);
            }
        }

        private void PollDesktopNotifications(AchievementManager current, AchievementGameSession session,
            string title, IReadOnlyDictionary<string, string> names)
        {
            if (!System.Threading.Monitor.TryEnter(gameSync))
                return;

            try
            {
                if (!ReferenceEquals(session, gameSession) || !ReferenceEquals(current, gameManager) ||
                    !GameSessionManager.IsGameRunning)
                    return;

                var unlocked = current.PollGame(session);
                if (unlocked.Count > 0)
                {
                    desktopNotification.Enqueue(title, unlocked.Select(state => names[state.Definition.Id]).ToArray(),
                        SoundPlayer.Volume);
                }
            }
            finally
            {
                System.Threading.Monitor.Exit(gameSync);
            }
        }

        private void StopDesktopPolling()
        {
            desktopPoll?.Dispose();
            desktopPoll = null;
        }
#endif

        private void GameExited()
        {
            if (!FeatureEnabled)
                return;

            AchievementGameSession? session;
            AchievementManager? current;

            lock (gameSync)
            {
#if WINFORMS
                StopDesktopPolling();
#endif
                session = gameSession;
                gameSession = null;
                current = gameManager;
                gameManager = null;
            }

            if (current == null || !ReferenceEquals(current, manager))
                return;

            int accountId = AccountSession.AccountId;
            string token = AccountSession.Token;

            _ = Task.Run(() =>
            {
                IReadOnlyList<AchievementState> unlocked = current.EndGame(session);
                WindowManager.AddCallback(new Action(() =>
                {
                    if (Killed || !ReferenceEquals(current, manager))
                        return;

                    if (Visible)
                        Populate();

                    if (unlocked.Count > 0)
                        notification.Show(GetName(unlocked[0].Definition), unlocked.Count);
                }), null);

                var beforeCloud = new HashSet<string>(current.Snapshot.States.Where(state => state.Unlocked).Select(state => state.Definition.Id));
                string message = SyncCloud(current, accountId, token);
                var cloudUnlocks = current.Snapshot.States.Where(state => state.Unlocked && !beforeCloud.Contains(state.Definition.Id)).ToArray();
                WindowManager.AddCallback(new Action(() =>
                {
                    if (Killed || !ReferenceEquals(current, manager))
                        return;

                    cloudMessage = message;
                    if (Visible)
                        Populate();

                    if (cloudUnlocks.Length > 0)
                        notification.Show(GetName(cloudUnlocks[0].Definition), cloudUnlocks.Length);
                }), null);
            });
        }

        private static string GetName(AchievementDefinition definition) =>
            Translation.Instance.LookUp($"INI:Achievements:{definition.Id}:Name", definition.Name);

        private void Populate()
        {
            string? selectedId = list.SelectedIndex >= 0 && list.SelectedIndex < displayedStates.Count
                ? displayedStates[list.SelectedIndex].Definition.Id : null;
            AchievementSnapshot snapshot = manager.Snapshot;
            displayedStates = snapshot.States.Where(state => !state.Definition.Hidden || state.Unlocked).ToArray();
            list.Clear();

            foreach (AchievementState state in displayedStates)
            {
                string imageName = state.Unlocked ? "favActive.png" : "favInactive.png";
                Texture2D? image = AssetLoader.AssetExists(imageName) ? AssetLoader.LoadTexture(imageName) : null;
                list.AddItem(GetName(state.Definition), image, true,
                    state.Unlocked ? UISettings.ActiveSettings.AltColor : UISettings.ActiveSettings.TextColor);
            }

            int selectedIndex = displayedStates.ToList().FindIndex(state => state.Definition.Id == selectedId);
            list.SelectedIndex = displayedStates.Count == 0 ? -1 : Math.Max(0, selectedIndex);
            summary.Text = string.Format("{0} / {1} unlocked".L10N("Client:Achievements:Summary"),
                displayedStates.Count(state => state.Unlocked), displayedStates.Count);
            footer.Text = snapshot.Status switch
            {
                AchievementReadStatus.Missing => "No achievement progress recorded yet.".L10N("Client:Achievements:NoRecords"),
                AchievementReadStatus.Unavailable => "Achievement records are busy or unavailable. Try Refresh.".L10N("Client:Achievements:RecordsUnavailable"),
                AchievementReadStatus.UnsupportedVersion => "These achievement records require a newer client.".L10N("Client:Achievements:UnsupportedRecords"),
                AchievementReadStatus.Invalid => "Achievement records could not be read. Previously loaded progress is still shown.".L10N("Client:Achievements:InvalidRecords"),
                _ => "Progress is saved on this computer.".L10N("Client:Achievements:LocalProgress")
            };
            if (catalog.CloudSync && !string.IsNullOrEmpty(cloudMessage))
                footer.Text = cloudMessage;
            ShowSelectedAchievement();
        }

        private void ShowSelectedAchievement()
        {
            if (list.SelectedIndex < 0 || list.SelectedIndex >= displayedStates.Count)
            {
                achievementName.Text = string.Empty;
                description.Text = string.Empty;
                status.Text = string.Empty;
                completedAt.Visible = false;
                progress.Visible = false;
                progressBar.Visible = false;
                bestRecord.Visible = false;
                icon.BackgroundTexture = null;
                return;
            }

            AchievementState state = displayedStates[list.SelectedIndex];
            AchievementDefinition definition = state.Definition;
            achievementName.Text = GetName(definition);
            description.Text = Translation.Instance.LookUp($"INI:Achievements:{definition.Id}:Description", definition.Description).Replace("@", "\n");
            status.Text = state.Unlocked ? "Unlocked".L10N("Client:Achievements:Unlocked") : "Locked".L10N("Client:Achievements:Locked");
            status.RemapColor = state.Unlocked ? UISettings.ActiveSettings.AltColor : UISettings.ActiveSettings.TextColor;
            completedAt.Visible = state.Unlocked;
            completedAt.Text = state.CompletedAt.HasValue
                ? string.Format(CultureInfo.CurrentCulture, "Completed: {0:yyyy-MM-dd}".L10N("Client:Achievements:CompletedAt"),
                    DateTimeOffset.FromUnixTimeSeconds(state.CompletedAt.Value).ToOffset(TimeSpan.FromHours(8)))
                : "Completion date was not recorded.".L10N("Client:Achievements:CompletionDateUnknown");
            string imageName = string.IsNullOrEmpty(definition.Icon)
                ? (state.Unlocked ? "favActive.png" : "favInactive.png") : definition.Icon;
            icon.BackgroundTexture = AssetLoader.AssetExists(imageName) ? AssetLoader.LoadTexture(imageName) : null;
            progressBar.Visible = definition.Target > 0;
            progress.Visible = progressBar.Visible;

            if (definition.Target > 0)
            {
                progress.Text = string.Format("{0:N0} / {1:N0}".L10N("Client:Achievements:Progress"), state.Progress, definition.Target);
                progressBar.Value = state.Unlocked ? 1000 : (int)Math.Max(0, Math.Min(1000, (decimal)state.Progress * 1000 / definition.Target));
            }

            bestRecord.Visible = definition.RecordKey.Length > 0;
            bestRecord.Text = state.Record.HasValue
                ? string.Format("Best: {0}".L10N("Client:Achievements:BestRecord"), FormatRecord(state.Record.Value, definition.RecordFormat))
                : "No record yet.".L10N("Client:Achievements:NoBestRecord");
        }

        private static string FormatRecord(long value, string format)
        {
            if (value < 0 || format == "Number")
                return value.ToString("N0", CultureInfo.CurrentCulture);

            long seconds = format == "Frames" ? value / 15 : value;

            return string.Format(CultureInfo.CurrentCulture, "{0}:{1:00}", seconds / 60, seconds % 60);
        }

        public override void Update(GameTime gameTime)
        {
            if (Parent?.IsActive == true && Keyboard.PressedKeys.Contains(Keys.Escape))
                Close();

            base.Update(gameTime);
        }

        public override void Kill()
        {
            GameSessionManager.GameStarting -= GameStarting;
#if WINFORMS
            GameSessionManager.GameStarted -= StartDesktopNotifications;
            lock (gameSync)
            {
                StopDesktopPolling();
                gameSession = null;
                gameManager = null;
                desktopNotification.Dispose();
            }
#endif
            GameSessionManager.GameExited -= GameExited;
            AccountSession.SessionChanged -= AccountChanged;
            notification.Kill();
            WindowManager.RemoveControl(notification);
            base.Kill();
        }
    }
}
