using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ClientCore;
using DTAClient.Domain.Multiplayer.CnCNet;
using ClientCore.Extensions;

using ClientGUI;
using ClientUpdater;
using DTAClient.Domain.Multiplayer;
using DTAClient.Online;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Rampastring.Tools;
using Rampastring.XNAUI;
using System.Diagnostics;

namespace DTAClient.DXGUI.Generic
{
    public partial class LoadingScreen : XNAWindow
    {
        public LoadingScreen(
            CnCNetManager cncnetManager,
            WindowManager windowManager,
            IServiceProvider serviceProvider,
            MapLoader mapLoader,
            Random random
        ) : base(windowManager)
        {
            this.cncnetManager = cncnetManager;
            this.serviceProvider = serviceProvider;
            this.mapLoader = mapLoader;
            this.random = random;
        }

        private MapLoader mapLoader;

        private Random random;

        private bool visibleSpriteCursor;

        private Task updaterInitTask;
        private Task mapLoadTask;

        private readonly CnCNetManager cncnetManager;
        private readonly IServiceProvider serviceProvider;

        private List<string> randomTextures;

        public override void Initialize()
        {
            ClientRectangle = new Rectangle(0, 0, 800, 600);
            Name = "LoadingScreen";
            if (string.Equals(ClientConfiguration.Instance.LocalGame, "WOD", StringComparison.OrdinalIgnoreCase))
                InitializeLogoAssembly();
            else
                BackgroundTexture = AssetLoader.LoadTexture("loadingscreen.png");

            base.Initialize();

            CenterOnParent();

            bool initUpdater = !ClientConfiguration.Instance.ModMode;

            if (initUpdater)
            {
                updaterInitTask = new Task(InitUpdater);
                updaterInitTask.Start();
            }

            mapLoader.Initialize();
            mapLoadTask = mapLoader.LoadMapsAsync();

            if (Cursor.Visible)
            {
                Cursor.Visible = false;
                visibleSpriteCursor = true;
            }
        }

        protected override void GetINIAttributes(IniFile iniFile)
        {
            base.GetINIAttributes(iniFile);

            randomTextures = iniFile.GetStringListValue(Name, "RandomBackgroundTextures", string.Empty).ToList();

            if (randomTextures.Count == 0)
                return;

            BackgroundTexture = AssetLoader.LoadTexture(randomTextures[random.Next(randomTextures.Count)]);
        }

        protected override void SetAttributesFromIni()
        {
            if (startupLogo == null)
                base.SetAttributesFromIni();
        }

        private void InitUpdater()
        {
            Logger.Log("Updater: Updater initialization task started.");

            Updater.OnLocalFileVersionsChecked += LogGameClientVersion;
            try
            {
                Updater.CheckLocalFileVersions();
            }
            finally
            {
                Updater.OnLocalFileVersionsChecked -= LogGameClientVersion;
            }

            Logger.Log("Updater: Updater initialization task completed.");
        }

        private void LogGameClientVersion()
        {
            Logger.Log($"Game Client Version: {ClientConfiguration.Instance.LocalGame} {Updater.GameVersion}");
        }

        private void Finish()
        {
            Logger.Log("LoadingScreen: Finish waiting for updater and map loading tasks. Proceeding to main menu.");

            ProgramConstants.GAME_VERSION = ClientConfiguration.Instance.ModMode ?
                "N/A" : Updater.GameVersion;

            MainMenu mainMenu = serviceProvider.GetService<MainMenu>();

            WindowManager.AddAndInitializeControl(mainMenu);
            mainMenu.PostInit();

            if (UserINISettings.Instance.AutomaticCnCNetLogin &&
                NameValidator.IsNameValid(ProgramConstants.PLAYERNAME, out _) == NameValidationError.None)
            {
                cncnetManager.Connect();
            }

            if (!UserINISettings.Instance.PrivacyPolicyAccepted)
            {
                WindowManager.AddAndInitializeControl(new PrivacyNotification(WindowManager));
            }

            WindowManager.RemoveControl(this);
            startupLogo?.Dispose();
            startupBackdrop?.Dispose();

            Cursor.Visible = visibleSpriteCursor;

            Logger.Log(FormattableString.Invariant($"Startup complete. Client is ready. Total startup time: {PreStartup.StartupElapsed.TotalSeconds:F3} s."));
        }

        private TimeSpan Update_LastLogTime = TimeSpan.Zero;
        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
            if (startupLogo != null)
            {
                UpdateStartupBounds();
                logoElapsed += (float)gameTime.ElapsedGameTime.TotalSeconds;
                if (Keyboard.PressedKeys.Contains(Keys.Escape))
                    skipLogoAssembly = true;
            }

            bool updaterDone = updaterInitTask == null || updaterInitTask.Status == TaskStatus.RanToCompletion;
            bool mapLoadDone = mapLoadTask.Status == TaskStatus.RanToCompletion;

            if (startupLogo != null)
            {
                float maps = mapLoadDone ? 1f : mapLoader.InitialLoadProgress;
                float progress = updaterInitTask == null ? maps : maps * 0.9f + (updaterDone ? 0.1f : 0f);
                startupProgressPercent = updaterDone && mapLoadDone
                    ? 100
                    : Math.Max(startupProgressPercent, Math.Min((int)(progress * 100), 99));
            }

            if (updaterDone && mapLoadDone)
            {
                if (startupLogo == null ||
                    (drawnCompleteProgress && (skipLogoAssembly || logoElapsed >= MinimumStartupSeconds)))
                    Finish();
                return;
            }

            bool updaterFaulted = updaterInitTask != null && updaterInitTask.IsFaulted;
            if (updaterFaulted)
                throw new Exception("Updater initialization task failed.", updaterInitTask.Exception);

            bool mapLoadFaulted = mapLoadTask.IsFaulted;
            if (mapLoadFaulted)
                throw new Exception("Map loading task failed.", mapLoadTask.Exception);

            var timeSinceLastLog = gameTime.TotalGameTime.Subtract(Update_LastLogTime);
            if (timeSinceLastLog > TimeSpan.FromSeconds(5))
            {
                Update_LastLogTime = gameTime.TotalGameTime;

                string logMessage;
                if (!updaterDone && !mapLoadDone)
                    logMessage = "LoadingScreen: Waiting for updater initialization and loading maps...";
                else if (!updaterDone)
                    logMessage = "LoadingScreen: Waiting for updater initialization...";
                else if (!mapLoadDone)
                    logMessage = "LoadingScreen: Waiting for loading maps...";
                else
                    throw new Exception("Assert failed. No pending tasks. This should not happen.");

                Debug.WriteLine(logMessage);
                Logger.Log(logMessage);
            }
        }
    }
}
