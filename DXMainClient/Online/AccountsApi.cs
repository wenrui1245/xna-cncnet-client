using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;

using ClientCore;

using Rampastring.Tools;

namespace DTAClient.Online
{
    /// <summary>
    /// Result of a War of Dawn accounts API call.
    /// </summary>
    public class ApiResult
    {
        public bool Ok { get; set; }
        public int StatusCode { get; set; }
        /// <summary>Localized or raw error message returned by the server.</summary>
        public string Error { get; set; }
        /// <summary>The full parsed JSON payload (null on transport failure).</summary>
        public JsonElement? Data { get; set; }
        /// <summary>True when the request could not reach the server at all.</summary>
        public bool TransportError { get; set; }

        public string GetString(string name)
        {
            if (Data == null)
                return null;
            try
            {
                var prop = Data.Value.GetProperty(name);
                return prop.ValueKind == JsonValueKind.String ? prop.GetString() : prop.ToString();
            }
            catch (KeyNotFoundException)
            {
                return null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        public bool GetBool(string name, bool defaultValue = false)
        {
            if (Data == null)
                return defaultValue;
            try
            {
                return Data.Value.GetProperty(name).GetBoolean();
            }
            catch
            {
                return defaultValue;
            }
        }

        public int GetInt(string name, int defaultValue = 0)
        {
            if (Data == null)
                return defaultValue;
            try
            {
                return Data.Value.GetProperty(name).GetInt32();
            }
            catch
            {
                return defaultValue;
            }
        }

        public long GetTimestamp(string name)
        {
            return Data.HasValue && Data.Value.TryGetProperty(name, out var property) &&
                property.ValueKind == JsonValueKind.Number && property.TryGetInt64(out long timestamp)
                ? timestamp
                : 0;
        }
    }

    /// <summary>
    /// HTTP client for the War of Dawn accounts API.
    /// All methods are synchronous and must be called from a background thread.
    /// </summary>
    public static class AccountsApi
    {
        /// <summary>
        /// Base URL of the accounts API. Configurable through ClientDefinitions.ini
        /// ("Settings", "AccountApiBaseUrl") so the mod can point the client at an
        /// HTTPS endpoint (e.g. https://host/api served by nginx TLS) without
        /// rebuilding. Falls back to the built-in address when unset.
        /// </summary>
        public static string BaseUrl { get; } = LoadBaseUrl();

        private const string DefaultBaseUrl = "https://1.13.193.56/api";

        private static string LoadBaseUrl()
        {
            try
            {
                var clientDefinitionsIni = new IniFile(SafePath.CombineFilePath(
                    ProgramConstants.GetBaseResourcePath(), ClientConfiguration.CLIENT_DEFS));

                string url = clientDefinitionsIni.GetStringValue("Settings", "AccountApiBaseUrl", string.Empty)?.Trim();

                if (Uri.TryCreate(url, UriKind.Absolute, out var endpoint) &&
                    endpoint.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(endpoint.UserInfo))
                    return url.TrimEnd('/');
            }
            catch (Exception ex)
            {
                Logger.Log("AccountsApi: could not read AccountApiBaseUrl from ClientDefinitions.ini: " + ex.Message);
            }

            return DefaultBaseUrl;
        }

        private const int TimeoutMs = 20000;

        public static ApiResult SyncAchievementMatches(string token, IReadOnlyList<Dictionary<string, string>> matches)
            => Request("POST", "/achievements/sync", JsonSerializer.Serialize(new Dictionary<string, object>
            {
                ["token"] = token,
                ["hwid"] = HwidUtil.GetHwid(),
                ["protocol"] = 2,
                ["matches"] = matches,
            }));

        public static ApiResult Login(string account, string password, string hwid)
            => Post("/login", new Dictionary<string, string>
            {
                ["account"] = account,
                ["password"] = password,
                ["hwid"] = hwid,
            });

        public static ApiResult GuestStart(string hwid)
            => Post("/guest/start", new Dictionary<string, string>
            {
                ["hwid"] = hwid,
            });

        /// <summary>
        /// Queries the guest trial status for this machine / network.
        /// Returns used / remaining / ever_used.
        /// </summary>
        public static ApiResult GuestStatus(string hwid)
            => Post("/guest/status", new Dictionary<string, string>
            {
                ["hwid"] = hwid,
            });

        public static ApiResult GuestHeartbeat(string token, string hwid)
            => Post("/guest/heartbeat", new Dictionary<string, string>
            {
                ["token"] = token,
                ["hwid"] = hwid,
            });

        /// <summary>
        /// Refreshes the session info of a remembered session (nickname, kind,
        /// admin flag, masked e-mail) after an automatic login. The hardware
        /// fingerprint is verified server-side on every client startup, so a
        /// session can only be used on the machine it was issued to.
        /// </summary>
        public static ApiResult SessionInfo(string token, string hwid)
            => Post("/session/info", new Dictionary<string, string>
            {
                ["token"] = token,
                ["hwid"] = hwid,
            });

        /// <summary>
        /// Reports to the server that a guest has launched the game. The server
        /// keeps billing the guest's trial time (within a grace window) even if
        /// the client is closed while the game is still running.
        /// </summary>
        public static ApiResult GuestGameStart(string token)
            => Post("/guest/game/start", new Dictionary<string, string>
            {
                ["token"] = token,
            });

        /// <summary>Reports that the guest's game process has exited.</summary>
        public static ApiResult GuestGameEnd(string token)
            => Post("/guest/game/end", new Dictionary<string, string>
            {
                ["token"] = token,
            });

        public static ApiResult GetCaptcha()
            => Post("/captcha/new", new Dictionary<string, string>());

        public static ApiResult RegisterInit(string username, string password, string email,
            string hwid, string captchaId, string captchaCode)
            => Post("/register/init", new Dictionary<string, string>
            {
                ["username"] = username,
                ["password"] = password,
                ["email"] = email,
                ["hwid"] = hwid,
                ["captchaId"] = captchaId,
                ["captchaCode"] = captchaCode,
            });

        public static ApiResult RegisterDelivery(string deliveryId)
            => Post("/register/delivery", new Dictionary<string, string> { ["deliveryId"] = deliveryId });

        public static ApiResult RegisterConfirm(string username, string code, string hwid)
            => Post("/register/confirm", new Dictionary<string, string>
            {
                ["username"] = username,
                ["code"] = code,
                ["hwid"] = hwid,
            });

        public static ApiResult UnbindInit(string account)
            => Post("/unbind/init", new Dictionary<string, string>
            {
                ["account"] = account,
            });

        public static ApiResult UnbindConfirm(string account, string password, string code)
            => Post("/unbind/confirm", new Dictionary<string, string>
            {
                ["account"] = account,
                ["password"] = password,
                ["code"] = code,
            });

        public static ApiResult ResetPasswordInit(string account)
            => Post("/password/reset/init", new Dictionary<string, string> { ["account"] = account });

        public static ApiResult ResetPasswordConfirm(string account, string code, string newPassword)
            => Post("/password/reset/confirm", new Dictionary<string, string>
            {
                ["account"] = account,
                ["code"] = code,
                ["newPassword"] = newPassword,
            });

        public static ApiResult ChangePassword(string token, string password, string newPassword)
            => Post("/password/change", new Dictionary<string, string>
            {
                ["token"] = token,
                ["password"] = password,
                ["newPassword"] = newPassword,
            });

        public static ApiResult Logout(string token)
            => Post("/logout", new Dictionary<string, string> { ["token"] = token });

        public static ApiResult ListSessions(string token)
            => Post("/session/list", new Dictionary<string, string> { ["token"] = token });

        public static ApiResult RevokeAllSessions(string token)
            => Post("/session/revoke-all", new Dictionary<string, string> { ["token"] = token });

        public static ApiResult Rename(string token, string newName)
            => Post("/rename", new Dictionary<string, string>
            {
                ["token"] = token,
                ["newName"] = newName,
            });

        public static ApiResult AdminBan(string adminToken, string target)
            => Post("/admin/ban", new Dictionary<string, string>
            {
                ["token"] = adminToken,
                ["target"] = target,
            });

        public static ApiResult AdminUnban(string adminToken, string target)
            => Post("/admin/unban", new Dictionary<string, string>
            {
                ["token"] = adminToken,
                ["target"] = target,
            });

        /// <summary>
        /// Fetches the global banned-word list used to censor chat messages.
        /// </summary>
        public static ApiResult GetBannedWords() => Get("/bannedwords");

        private static ApiResult Post(string path, Dictionary<string, string> body)
        {
            if (body.ContainsKey("token"))
                body["hwid"] = HwidUtil.GetHwid();

            return Request("POST", path, JsonSerializer.Serialize(body));
        }

        private static ApiResult Get(string path)
            => Request("GET", path, null);

        private static ApiResult Request(string method, string path, string jsonBody)
        {
            try
            {
                var request = (HttpWebRequest)WebRequest.Create(BaseUrl + path);
                request.Method = method;
                request.AllowAutoRedirect = false;
                request.Timeout = TimeoutMs;
                request.ReadWriteTimeout = TimeoutMs;
                request.ContentType = "application/json; charset=utf-8";

                if (jsonBody != null)
                {
                    byte[] data = Encoding.UTF8.GetBytes(jsonBody);
                    request.ContentLength = data.Length;
                    using (var stream = request.GetRequestStream())
                        stream.Write(data, 0, data.Length);
                }

                using var response = (HttpWebResponse)request.GetResponse();
                string text = ReadResponse(response);
                return ParseResult((int)response.StatusCode, text);
            }
            catch (WebException ex)
            {
                if (ex.Response is HttpWebResponse errorResponse)
                {
                    string text = ReadResponse(errorResponse);
                    return ParseResult((int)errorResponse.StatusCode, text);
                }

                return new ApiResult
                {
                    Ok = false,
                    TransportError = true,
                    Error = "Could not connect to the account server. Please check your network connection.",
                    StatusCode = 0,
                };
            }
            catch (Exception ex)
            {
                return new ApiResult
                {
                    Ok = false,
                    TransportError = true,
                    Error = "Account server request failed: " + ex.Message,
                    StatusCode = 0,
                };
            }
        }

        private static string ReadResponse(HttpWebResponse response)
        {
            using var stream = response.GetResponseStream();
            using var reader = new StreamReader(stream, Encoding.UTF8);
            return reader.ReadToEnd();
        }

        private static ApiResult ParseResult(int statusCode, string text)
        {
            var result = new ApiResult { StatusCode = statusCode };
            try
            {
                using var doc = JsonDocument.Parse(text ?? "{}");
                // JsonDocument is disposed here, so clone the root element.
                result.Data = doc.RootElement.Clone();
                result.Ok = result.Data.Value.TryGetProperty("ok", out var okProp) && okProp.ValueKind == JsonValueKind.True;
                if (!result.Ok && result.Data.Value.TryGetProperty("error", out var errProp))
                    result.Error = errProp.GetString();
                else if (result.Data.Value.TryGetProperty("success", out var succProp) && succProp.ValueKind == JsonValueKind.False)
                {
                    result.Ok = false;
                    if (result.Data.Value.TryGetProperty("error", out var errProp2))
                        result.Error = errProp2.GetString();
                }
                else if (statusCode >= 400 && string.IsNullOrEmpty(result.Error))
                    result.Error = "Server error (HTTP " + statusCode + ").";
            }
            catch (Exception ex)
            {
                result.Ok = false;
                result.Error = "Failed to parse server response: " + ex.Message;
            }

            return result;
        }
    }
}
