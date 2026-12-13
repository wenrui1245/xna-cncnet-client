using ClientCore;
using ClientCore.Accounts;
using ClientCore.Extensions;

using Rampastring.Tools;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Threading;

namespace DTAClient.Online
{
    /// <summary>
    /// Kind of the logged-in account.
    /// </summary>
    public enum AccountKind
    {
        None = 0,
        User = 1,
        Guest = 2,
    }

    /// <summary>
    /// Holds the current War of Dawn account session (token, nickname, privileges)
    /// and the global banned-word list used for chat censoring.
    /// </summary>
    public static class AccountSession
    {
        private const string BANNED_WORDS_CACHE_FILE = "bannedwords.txt";

        /// <summary>Session token issued by the accounts API. Empty when logged out.</summary>
        public static string Token { get; private set; } = string.Empty;

        /// <summary>Immutable server account ID, populated only after authentication.</summary>
        public static int AccountId { get; private set; }

        /// <summary>Nickname associated with the current session.</summary>
        public static string Nickname { get; private set; } = string.Empty;

        /// <summary>Whether the current session is a guest trial session.</summary>
        public static AccountKind Kind { get; private set; } = AccountKind.None;

        /// <summary>Whether the current session belongs to an administrator.</summary>
        public static bool IsAdmin { get; private set; }

        public static bool IsRemembered { get; private set; }

        private static long expiresAt;
        private static RememberedAccountSession rememberedSession;
        private static long lastCacheSave;
        public static bool CanUseOfflineSession => IsRemembered && Kind == AccountKind.User &&
            rememberedSession != null && rememberedSession.IsUsable(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        public static bool HasExpired { get; private set; }
        public static bool NeedsExpiryRefresh => HasSession && Kind == AccountKind.User && (expiresAt == 0 || IsRemembered && !CanUseOfflineSession);

        /// <summary>The masked e-mail address of the current account (e.g. 3***6@qq.com).</summary>
        public static string MaskedEmail { get; private set; } = string.Empty;

        /// <summary>Remaining guest trial seconds. Negative when unknown.</summary>
        public static int GuestRemainingSeconds { get; set; } = -1;

        public static EventHandler SessionChanged;

        /// <summary>Whether a session (regular or guest) is currently stored.</summary>
        public static bool HasSession => Kind != AccountKind.None && !string.IsNullOrEmpty(Token);

        /// <summary>Global banned words for chat censoring (lowercase).</summary>
        private static readonly List<string> bannedWords = new List<string>();
        private static readonly object bannedWordsLocker = new object();

        /// <summary>
        /// Initializes the session from the values persisted in UserINISettings.
        /// Called once during client startup.
        /// </summary>
        public static void LoadFromSettings()
        {
            Token = DecryptStoredToken(UserINISettings.Instance.AccountToken.Value ?? string.Empty);
            rememberedSession = null;
            AccountId = 0;
            Kind = string.IsNullOrEmpty(Token) ? AccountKind.None : AccountKind.User;
            Nickname = UserINISettings.Instance.AccountNickname.Value ?? string.Empty;
            MaskedEmail = UserINISettings.Instance.AccountMaskedEmail.Value ?? string.Empty;
            IsAdmin = false; // refreshed from the server via /session/info after auto-login
            ProgramConstants.IsAdmin = false;
            IsRemembered = !string.IsNullOrEmpty(Token);
            long.TryParse(UserINISettings.Instance.AccountExpiresAt.Value, NumberStyles.None,
                CultureInfo.InvariantCulture, out expiresAt);
            if (Token.StartsWith("{", StringComparison.Ordinal))
            {
                try
                {
                    rememberedSession = JsonSerializer.Deserialize<RememberedAccountSession>(Token);
                    if (rememberedSession == null || !rememberedSession.IsUsable(DateTimeOffset.UtcNow.ToUnixTimeSeconds()))
                    {
                        ClearSession(expired: true);
                        return;
                    }
                    Token = rememberedSession.Token;
                    Nickname = rememberedSession.Nickname;
                    MaskedEmail = rememberedSession.MaskedEmail;
                    AccountId = rememberedSession.AccountId;
                    expiresAt = rememberedSession.ExpiresAt;
                    Kind = AccountKind.User;
                    SaveRememberedSession();
                }
                catch (JsonException)
                {
                    ClearSession();
                    return;
                }
            }
            ExpireIfNeeded();
        }

        /// <summary>
        /// Stores a session and persists it into UserINISettings.
        /// </summary>
        public static void SetSession(string token, string nickname, AccountKind kind, bool isAdmin,
            string maskedEmail = null, bool remember = true, int accountId = 0, long expiration = 0)
        {
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            bool sameSession = kind == AccountKind.User && token == Token && rememberedSession != null;
            if (sameSession && expiration > 0)
                expiration = Math.Min(expiration, rememberedSession.ExpiresAt);
            expiresAt = kind == AccountKind.User ? Math.Min(expiration, now + RememberedAccountSession.MaximumLifetimeSeconds) : 0;
            if (kind != AccountKind.None)
                HasExpired = false;
            AccountId = kind == AccountKind.User ? accountId : 0;
            Token = token ?? string.Empty;
            Nickname = nickname ?? string.Empty;
            Kind = kind;
            IsAdmin = isAdmin;
            MaskedEmail = maskedEmail ?? string.Empty;
            IsRemembered = remember && kind == AccountKind.User;

            rememberedSession = IsRemembered && AccountId > 0 && expiresAt > now
                ? new RememberedAccountSession
                {
                    Token = Token, Nickname = Nickname, MaskedEmail = MaskedEmail, AccountId = AccountId,
                    VerifiedAt = sameSession ? rememberedSession.VerifiedAt : now,
                    ExpiresAt = expiresAt, LastSeenAt = now
                }
                : null;
            lastCacheSave = now;
            UserINISettings.Instance.AccountToken.Value = IsRemembered
                ? EncryptStoredToken(rememberedSession != null ? JsonSerializer.Serialize(rememberedSession) : Token)
                : string.Empty;
            UserINISettings.Instance.AccountExpiresAt.Value = IsRemembered && expiresAt > 0
                ? expiresAt.ToString(CultureInfo.InvariantCulture)
                : string.Empty;
            UserINISettings.Instance.AccountNickname.Value = Nickname;
            UserINISettings.Instance.AccountKind.Value = KindToString(kind);
            UserINISettings.Instance.AccountMaskedEmail.Value = MaskedEmail;
            UserINISettings.Instance.SaveSettings();

            ProgramConstants.IsAdmin = isAdmin && kind == AccountKind.User;
            SessionChanged?.Invoke(null, EventArgs.Empty);
        }

        // ---------------- Token storage encryption (DPAPI) ----------------

        private const string ENCRYPTED_TOKEN_PREFIX = "dpapi:";
        private static readonly byte[] TOKEN_ENTROPY = System.Text.Encoding.UTF8.GetBytes("WarOfDawn.AccountSession.Token.v1");

        /// <summary>
        /// Encrypts the session token for local storage with DPAPI (current
        /// Windows user + machine). The protected payload includes the token, account
        /// ID and fixed expiry so editing the visible INI fields cannot extend offline access.
        /// Legacy encrypted tokens require an online verification to populate this payload.
        /// </summary>
        private static string EncryptStoredToken(string token)
        {
            if (string.IsNullOrEmpty(token))
                return string.Empty;

            try
            {
                byte[] encrypted = System.Security.Cryptography.ProtectedData.Protect(
                    System.Text.Encoding.UTF8.GetBytes(token), TOKEN_ENTROPY,
                    System.Security.Cryptography.DataProtectionScope.CurrentUser);
                return ENCRYPTED_TOKEN_PREFIX + Convert.ToBase64String(encrypted);
            }
            catch (Exception ex)
            {
                Logger.Log("AccountSession: failed to encrypt the session token: " + ex.Message);
                return string.Empty;
            }
        }

        private static string DecryptStoredToken(string stored)
        {
            if (string.IsNullOrEmpty(stored))
                return string.Empty;

            if (!stored.StartsWith(ENCRYPTED_TOKEN_PREFIX, StringComparison.Ordinal))
                return string.Empty; // Invalidate credentials saved before secure storage was introduced.

            try
            {
                byte[] decrypted = System.Security.Cryptography.ProtectedData.Unprotect(
                    Convert.FromBase64String(stored.Substring(ENCRYPTED_TOKEN_PREFIX.Length)),
                    TOKEN_ENTROPY, System.Security.Cryptography.DataProtectionScope.CurrentUser);
                return System.Text.Encoding.UTF8.GetString(decrypted);
            }
            catch (Exception ex)
            {
                Logger.Log("AccountSession: failed to decrypt the stored session token: " + ex.Message);
                return string.Empty;
            }
        }

        /// <summary>Updates the nickname of the current session (after a rename).</summary>
        public static void UpdateNickname(string nickname)
        {
            Nickname = nickname ?? string.Empty;
            if (rememberedSession != null)
            {
                rememberedSession.Nickname = Nickname;
                SaveRememberedSession();
            }
            UserINISettings.Instance.AccountNickname.Value = Nickname;
            UserINISettings.Instance.SaveSettings();
            SessionChanged?.Invoke(null, EventArgs.Empty);
        }

        /// <summary>Clears the current session (logout or session invalidation).</summary>
        public static void ClearSession(bool expired = false)
        {
            HasExpired = expired;
            SetSession(string.Empty, string.Empty, AccountKind.None, false);
        }

        /// <summary>Clears expired user credentials on the client UI thread.</summary>
        public static bool ExpireIfNeeded()
        {
            if (!HasSession || Kind != AccountKind.User)
                return false;

            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if ((expiresAt > 0 && now >= expiresAt) ||
                (rememberedSession != null && !rememberedSession.IsUsable(now)))
            {
                ClearSession(expired: true);
                return true;
            }

            if (rememberedSession != null && now - lastCacheSave >= 60)
                SaveRememberedSession();
            return false;
        }

        private static void SaveRememberedSession()
        {
            if (rememberedSession == null)
                return;
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            rememberedSession.Observe(now);
            UserINISettings.Instance.AccountToken.Value = EncryptStoredToken(JsonSerializer.Serialize(rememberedSession));
            UserINISettings.Instance.SaveSettings();
            lastCacheSave = now;
        }

        private static AccountKind ParseKind(string value)
        {
            switch ((value ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "user": return AccountKind.User;
                case "guest": return AccountKind.Guest;
                default: return AccountKind.None;
            }
        }

        private static string KindToString(AccountKind kind)
        {
            switch (kind)
            {
                case AccountKind.User: return "user";
                case AccountKind.Guest: return "guest";
                default: return string.Empty;
            }
        }

        /// <summary>
        /// Starts loading the banned-word list in the background.
        /// First loads the local cache (if present), then refreshes from the server.
        /// </summary>
        public static void LoadBannedWordsAsync()
        {
            LoadBannedWordsFromCache();
            new Thread(() =>
            {
                var result = AccountsApi.GetBannedWords();
                if (!result.Ok)
                {
                    Logger.Log("AccountSession: failed to refresh banned words: " + result.Error);
                    return;
                }

                var words = new List<string>();
                if (result.Data != null &&
                    result.Data.Value.TryGetProperty("words", out var wordsProp) &&
                    wordsProp.ValueKind == JsonValueKind.Array)
                {
                    foreach (var w in wordsProp.EnumerateArray())
                    {
                        string s = w.GetString();
                        if (!string.IsNullOrWhiteSpace(s))
                            words.Add(s.ToLowerInvariant());
                    }
                }

                if (words.Count == 0)
                    return;

                lock (bannedWordsLocker)
                {
                    bannedWords.Clear();
                    bannedWords.AddRange(words);
                }

                SaveBannedWordsToCache(words);
                Logger.Log("AccountSession: loaded " + words.Count + " banned words.");
            })
            { IsBackground = true, Name = "BannedWordsLoader" }.Start();
        }

        private static void LoadBannedWordsFromCache()
        {
            try
            {
                string path = Path.Combine(ProgramConstants.ClientUserFilesPath, BANNED_WORDS_CACHE_FILE);
                if (!File.Exists(path))
                    return;

                var words = new List<string>();
                foreach (string line in File.ReadAllLines(path))
                {
                    string s = line.Trim();
                    if (s.Length > 0)
                        words.Add(s.ToLowerInvariant());
                }

                lock (bannedWordsLocker)
                {
                    bannedWords.Clear();
                    bannedWords.AddRange(words);
                }
            }
            catch (Exception ex)
            {
                Logger.Log("AccountSession: failed to load banned words cache: " + ex.Message);
            }
        }

        private static void SaveBannedWordsToCache(List<string> words)
        {
            try
            {
                string path = Path.Combine(ProgramConstants.ClientUserFilesPath, BANNED_WORDS_CACHE_FILE);
                File.WriteAllLines(path, words);
            }
            catch (Exception ex)
            {
                Logger.Log("AccountSession: failed to save banned words cache: " + ex.Message);
            }
        }

        /// <summary>
        /// Censors banned words in the given text by replacing them with asterisks
        /// (case-insensitive direct matching). One asterisk per matched character.
        /// </summary>
        public static string CensorText(string text)
        {
            if (string.IsNullOrEmpty(text))
                return text;

            List<string> words;
            lock (bannedWordsLocker)
                words = bannedWords;

            if (words.Count == 0)
                return text;

            foreach (string word in words)
            {
                if (string.IsNullOrEmpty(word))
                    continue;

                text = ReplaceAllIgnoreCase(text, word);
            }

            return text;
        }

        private static string ReplaceAllIgnoreCase(string text, string word)
        {
            while (true)
            {
                int index = text.IndexOf(word, StringComparison.OrdinalIgnoreCase);
                if (index < 0)
                    return text;
                text = text.Substring(0, index) + new string('*', word.Length) + text.Substring(index + word.Length);
            }
        }
    }
}
