using ClientCore;
using Microsoft.Xna.Framework;
using Rampastring.Tools;
using System;
using System.Collections.Generic;
using Rampastring.XNAUI;

namespace ClientGUI
{
    /// <summary>
    /// A sub-window to be displayed inside the game window.
    /// Supports easy reading of child controls' attributes from an INI file.
    /// </summary>
    public class XNAWindow : XNAWindowBase
    {
        private const string GENERIC_WINDOW_INI = "GenericWindow.ini";
        private const string GENERIC_WINDOW_SECTION = "GenericWindow";
        private const string EXTRA_CONTROLS = "ExtraControls";

        private WindowTransition motion;
        private bool? inputBeforeMotion;

        public XNAWindow(WindowManager windowManager) : base(windowManager)
        {
        }

        /// <summary>
        /// The INI file that was used for theming this window.
        /// </summary>
        protected IniFile ThemeIni { get; set; }

        public override float Alpha
        {
            get
            {
                return 1.0f;
            }
        }

        protected float MotionProgress => motion?.Progress ?? 1f;
        protected virtual bool LockInputDuringOpening => false;

        protected void UseWindowMotion(Vector2 offset, float openMilliseconds = 220f, float closeMilliseconds = 150f)
        {
            if (string.Equals(ClientConfiguration.Instance.LongGameName, "War of Dawn", StringComparison.OrdinalIgnoreCase))
                motion = new WindowTransition(this, offset, openMilliseconds, closeMilliseconds);
        }

        protected void StartOpeningMotion()
        {
            motion?.Open();
            UpdateMotionInput();
            UpdateMotionBackdrop();
        }

        protected void CloseWithMotion(Action afterClose = null)
        {
            void Finish()
            {
                Disable();
                afterClose?.Invoke();
            }

            if (motion == null || !Visible)
                Finish();
            else
                motion.Close(Finish);

            UpdateMotionInput();
        }

        private void UpdateMotionInput()
        {
            if (motion?.Active == true && (LockInputDuringOpening || motion.Closing))
            {
                inputBeforeMotion ??= InputEnabled;
                InputEnabled = false;
            }
            else if (inputBeforeMotion.HasValue)
            {
                InputEnabled = inputBeforeMotion.Value;
                inputBeforeMotion = null;
            }
        }

        private void UpdateMotionBackdrop()
        {
            if (motion != null && Visible && Parent is DarkeningPanel panel && panel.Children.Count <= 1)
            {
                // Keep the backdrop visible until the animated window is ready to close.
                panel.AlphaRate = 0f;
                panel.Alpha = MathHelper.Lerp(0.02f, 1f, motion.Progress);
            }
        }

        protected override void OnVisibleChanged(object sender, EventArgs args)
        {
            base.OnVisibleChanged(sender, args);
            if (!Initialized)
                return;

            if (Visible)
                StartOpeningMotion();
            else
            {
                motion?.Stop();
                UpdateMotionInput();
            }
        }

        public override void Update(GameTime gameTime)
        {
            bool wasMoving = motion?.Active == true;
            motion?.Update(gameTime);
            UpdateMotionInput();
            if (wasMoving)
                UpdateMotionBackdrop();
            if (Enabled)
                base.Update(gameTime);
        }

        protected virtual void SetAttributesFromIni()
        {
            if (SafePath.GetFile(ProgramConstants.GetResourcePath(), FormattableString.Invariant($"{Name}.ini")).Exists)
                GetINIAttributes(new CCIniFile(SafePath.CombineFilePath(ProgramConstants.GetResourcePath(), FormattableString.Invariant($"{Name}.ini"))));
            else if (SafePath.GetFile(ProgramConstants.GetBaseResourcePath(), FormattableString.Invariant($"{Name}.ini")).Exists)
                GetINIAttributes(new CCIniFile(SafePath.CombineFilePath(ProgramConstants.GetBaseResourcePath(), FormattableString.Invariant($"{Name}.ini"))));
            else if (SafePath.GetFile(ProgramConstants.GetResourcePath(), GENERIC_WINDOW_INI).Exists)
                GetINIAttributes(new CCIniFile(SafePath.CombineFilePath(ProgramConstants.GetResourcePath(), GENERIC_WINDOW_INI)));
            else
                GetINIAttributes(new CCIniFile(SafePath.CombineFilePath(ProgramConstants.GetBaseResourcePath(), GENERIC_WINDOW_INI)));
        }

        /// <summary>
        /// Reads this window's attributes from an INI file.
        /// </summary>
        protected virtual void GetINIAttributes(IniFile iniFile)
        {
            ThemeIni = iniFile;

            List<string> keys = iniFile.GetSectionKeys(Name);

            if (keys != null)
            {
                foreach (string key in keys)
                    ParseINIAttribute(iniFile, key, iniFile.GetStringValue(Name, key, String.Empty));
            }
            else
            {
                keys = iniFile.GetSectionKeys(GENERIC_WINDOW_SECTION);

                if (keys != null)
                {
                    foreach (string key in keys)
                        ParseINIAttribute(iniFile, key, iniFile.GetStringValue(GENERIC_WINDOW_SECTION, key, String.Empty));
                }
            }

            ParseExtraControls(iniFile, EXTRA_CONTROLS);
            ReadChildControlAttributes(iniFile);
        }

        public override void Initialize()
        {
            base.Initialize();

            SetAttributesFromIni();
        }
    }
}
