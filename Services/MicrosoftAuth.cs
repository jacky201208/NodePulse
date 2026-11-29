using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Text.Json.Nodes;

namespace NodePulse.Services
{
    public static partial class MicrosoftAuth
    {
        private const string DefaultClientId =
            "aab32d8a-26a0-4cd7-aa4e-8b01f706a5ad";

        private static string _overrideClientId = DefaultClientId;

        public static void Configure(string? clientId)
        {
            _overrideClientId = string.IsNullOrWhiteSpace(clientId)
                ? DefaultClientId
                : clientId.Trim();
        }

        public static string ClientId
        {
            get
            {
                var env = Environment.GetEnvironmentVariable("NODEPULSE_AZURE_CLIENT_ID");
                if (!string.IsNullOrWhiteSpace(env))
                    return env;

                if (!string.IsNullOrWhiteSpace(_overrideClientId))
                    return _overrideClientId;

                return DefaultClientId;
            }
        }

        private const string MsaAuthorizeBase =
            "https://login.microsoftonline.com/consumers/oauth2/v2.0";
        private const string XboxAuthenticate =
            "https://user.auth.xboxlive.com/user/authenticate";
        private const string XstsAuthorize =
            "https://xsts.auth.xboxlive.com/xsts/authorize";
        private const string MinecraftLogin =
            "https://api.minecraftservices.com/authentication/login_with_xbox";
        private const string MinecraftProfile =
            "https://api.minecraftservices.com/minecraft/profile";

        private static readonly HttpClient _http = new()
        {
            Timeout = TimeSpan.FromSeconds(30)
        };

        public static async Task<(DeviceCodeInfo? result, string? error)> RequestDeviceCodeAsync()
        {
            try
            {
                if (string.IsNullOrWhiteSpace(ClientId))
                    return (null, "鏈厤缃井杞櫥褰?Client ID锛岃璁剧疆鐜鍙橀噺 NODEPULSE_AZURE_CLIENT_ID");

                var form = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    { "client_id", ClientId },
                    { "scope", "XboxLive.signin offline_access" }
                });

                var url = $"{MsaAuthorizeBase}/devicecode";
                var resp = await _http.PostAsync(url, form);
                var text = await resp.Content.ReadAsStringAsync();

                if (!resp.IsSuccessStatusCode)
                {
                    var desc = TryGetNode(text)?["error_description"]?.GetValue<string>();
                    return (null, desc ?? $"鑾峰彇璁惧鐮佸け璐ワ紙HTTP {(int)resp.StatusCode}锛?);
                }

                var node = JsonNode.Parse(text);
                return (new DeviceCodeInfo
                {
                    DeviceCode = node!["device_code"]?.GetValue<string>() ?? "",
                    UserCode = node["user_code"]?.GetValue<string>() ?? "",
                    VerificationUri = node["verification_uri"]?.GetValue<string>() ?? "",
                    ExpiresIn = node["expires_in"]?.GetValue<int>() ?? 900,
                    Interval = node["interval"]?.GetValue<int>() ?? 5
                }, null);
            }
            catch (TaskCanceledException)
            {
                return (null, "璇锋眰瓒呮椂锛岃妫€鏌ョ綉缁?);
            }
            catch (HttpRequestException ex)
            {
                return (null, $"缃戠粶閿欒锛歿ex.Message}");
            }
            catch (Exception ex)
            {
                return (null, ex.Message);
            }
        }

        public static async Task<(MicrosoftLoginResult? result, string? error, bool cancelled)>
            PollAndLoginAsync(DeviceCodeInfo device, CancellationToken ct)
        {
            MicrosoftAccessToken? msaToken = null;
            var started = DateTime.UtcNow;

            while (ct.IsCancellationRequested == false)
            {
                if ((DateTime.UtcNow - started).TotalSeconds > device.ExpiresIn)
                    return (null, "鎺堟潈宸茶繃鏈燂紝璇烽噸鏂扮櫥褰?, true);

                try
                {
                    var form = new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        { "client_id", ClientId },
                        { "grant_type", "urn:ietf:params:oauth:grant-type:device_code" },
                        { "device_code", device.DeviceCode }
                    });

                    var url = $"{MsaAuthorizeBase}/token";
                    var resp = await _http.PostAsync(url, form, ct);
                    var text = await resp.Content.ReadAsStringAsync();

                    if (!resp.IsSuccessStatusCode)
                    {
                        var node = TryGetNode(text);
                        var err = node?["error"]?.GetValue<string>();

                        if (err == "authorization_pending")
                        {
                            await Task.Delay(device.Interval * 1000, ct);
                            continue;
                        }

                        if (err == "authorization_declined")
                            return (null, "鐢ㄦ埛鎷掔粷浜嗘巿鏉?, true);

                        if (err == "expired_token")
                            return (null, "鎺堟潈宸茶繃鏈燂紝璇烽噸鏂扮櫥褰?, true);

                        var desc = node?["error_description"]?.GetValue<string>();
                        return (null, desc ?? $"鐧诲綍澶辫触锛圚TTP {(int)resp.StatusCode}锛?, true);
                    }

                    var okNode = JsonNode.Parse(text);
                    msaToken = new MicrosoftAccessToken
                    {
                        AccessToken = okNode!["access_token"]?.GetValue<string>() ?? "",
                        RefreshToken = okNode["refresh_token"]?.GetValue<string>() ?? ""
                    };
                    break;
                }
                catch (TaskCanceledException)
                {
                    return (null, null, true);
                }
                catch (HttpRequestException ex)
                {
                    return (null, $"缃戠粶閿欒锛歿ex.Message}", true);
                }
                catch (Exception ex)
                {
                    return (null, ex.Message, true);
                }
            }

            if (ct.IsCancellationRequested || msaToken == null)
                return (null, null, true);

            return await CompleteLoginAsync(msaToken.AccessToken, msaToken.RefreshToken);
        }

        private static async Task<(MicrosoftLoginResult? result, string? error, bool cancelled)>
            CompleteLoginAsync(string msaAccessToken, string refreshToken)
        {
            try
            {
                var xbl = await DoPostJsonAsync<XboxAuthResponse>
                    (XboxAuthenticate, new Dictionary<string, object>
                    {
                        { "Properties", new Dictionary<string, object>
                            {
                                { "AuthMethod", "RPS" },
                                { "SiteName", "user.auth.xboxlive.com" },
                                { "RpsTicket", "d=" + msaAccessToken }
                            } },
                        { "RelyingParty", "http://auth.xboxlive.com" },
                        { "TokenType", "JWT" }
                    }, msaAccessToken, needBearer: false);

                string uhs = xbl?.DisplayClaims?.Xui?[0]?.Uhs ?? "";
                if (string.IsNullOrEmpty(uhs))
                    return (null, "鏃犳硶瑙ｆ瀽 Xbox 韬唤鏍囪瘑", true);

                var xsts = await DoPostJsonAsync<XstsResponse>
                    (XstsAuthorize, new Dictionary<string, object>
                    {
                        { "Properties", new Dictionary<string, object>
                            {
                                { "SandboxId", "RETAIL" },
                                { "UserTokens", new[] { xbl!.Token } }
                            } },
                        { "RelyingParty", "rp://api.minecraftservices.com/" },
                        { "TokenType", "JWT" }
                    }, msaAccessToken, needBearer: false);

                if (xsts == null || string.IsNullOrEmpty(xsts.Token))
                    return (null, "鏃犳硶鑾峰彇娓告垙鏈嶅姟鎺堟潈锛堣纭璇ヨ处鍙峰凡璐拱 Minecraft锛?, true);

                var xui = xsts.DisplayClaims?.Xui;
                var gamerTag = (xui != null && xui.Count > 0) ? xui[0].Gtg : "";
                if (!string.IsNullOrEmpty(gamerTag))
                    uhs = xui[0].Uhs;

                var mc = await DoPostJsonAsync<MinecraftAuthResponse>
                    (MinecraftLogin, new Dictionary<string, object>
                    {
                        { "identityToken", $"XBL3.0 x={uhs};{xsts.Token}" }
                    }, msaAccessToken, needBearer: false);

                if (mc == null || string.IsNullOrEmpty(mc.AccessToken))
                    return (null, "鏃犳硶鐧诲綍 Minecraft 鏈嶅姟", true);

                var profile = await DoGetJsonAsync<MinecraftProfile>
                    (MinecraftProfile, mc.AccessToken);

                if (profile == null || string.IsNullOrEmpty(profile.Name))
                    return (null, "鏈壘鍒版父鎴忚鑹诧紝璇峰厛璐拱骞跺垱寤鸿鑹?, true);

                return (new MicrosoftLoginResult
                {
                    Username = profile.Name,
                    Uuid = profile.Id,
                    AccessToken = mc.AccessToken,
                    RefreshToken = refreshToken
                }, null, false);
            }
            catch (Exception ex)
            {
                return (null, ex.Message, true);
            }
        }

        public static async Task<(string accessToken, string username, string uuid)?> TryRefreshAsync(
            string refreshToken)
        {
            if (string.IsNullOrEmpty(refreshToken))
                return null;

            try
            {
                var form = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    { "client_id", ClientId },
                    { "grant_type", "refresh_token" },
                    { "refresh_token", refreshToken }
                });

                var resp = await _http.PostAsync($"{MsaAuthorizeBase}/token", form);
                var text = await resp.Content.ReadAsStringAsync();

                if (!resp.IsSuccessStatusCode)
                {
                    Debug.WriteLine($"[MSAuth] Token refresh failed: {resp.StatusCode}");
                    return null;
                }

                var node = JsonNode.Parse(text);
                var newAccessToken = node?["access_token"]?.GetValue<string>() ?? "";
                var newRefreshToken = node?["refresh_token"]?.GetValue<string>() ?? refreshToken;

                if (string.IsNullOrEmpty(newAccessToken))
                    return null;

                var (result, error, _) = await CompleteLoginAsync(newAccessToken, newRefreshToken);
                if (result == null)
                {
                    Debug.WriteLine($"[MSAuth] Refresh chain failed: {error}");
                    return null;
                }

                return (result.AccessToken, result.Username, result.Uuid);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[MSAuth] Token refresh error: {ex.Message}");
                return null;
            }
        }

        private static async Task<T?> DoPostJsonAsync<T>(
            string url, object body, string? msaToken = null, bool needBearer = true)
            where T : class
        {
            var node = System.Text.Json.JsonSerializer.SerializeToNode(body)!;
            var content = new StringContent(node.ToJsonString(),
                System.Text.Encoding.UTF8, "application/json");

            var msg = new HttpRequestMessage(HttpMethod.Post, url) { Content = content };
            if (needBearer && !string.IsNullOrEmpty(msaToken))
                msg.Headers.Authorization =
                    new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", msaToken);

            var resp = await _http.SendAsync(msg);
            var text = await resp.Content.ReadAsStringAsync();
            if (!resp.IsSuccessStatusCode)
            {
                var errNode = TryGetNode(text);
                if (errNode?["XErr"] != null)
                {
                    long xerr = 0;
                    try { xerr = errNode["XErr"]!.GetValue<long>(); }
                    catch { }

                    switch (xerr)
                    {
                        case 2148916233:
                            throw new Exception("璇ヨ处鍙锋湭璐拱 Minecraft Java 鐗堬紝璇峰厛璐拱娓告垙");
                        case 2148916238:
                            throw new Exception("鏃犳硶鐧诲綍 Minecraft锛岃纭宸茶喘涔?Java 鐗堝苟缁戝畾鍒板井杞处鍙?);
                        case 2148916235:
                            throw new Exception("鎮ㄦ墍鍦ㄧ殑鍦板尯鏃犳硶浣跨敤璇ユ湇鍔?);
                        default:
                            throw new Exception($"Xbox 鐧诲綍琚嫆缁濓紙閿欒鐮?{xerr}锛?);
                    }
                }

                var desc = errNode?["error_description"]?.GetValue<string>();
                if (!string.IsNullOrEmpty(desc))
                    throw new Exception(desc);

                throw new Exception($"鐧诲綍澶辫触锛圚TTP {(int)resp.StatusCode}锛?);
            }

            return System.Text.Json.JsonSerializer.Deserialize<T>(text);
        }

        private static async Task<T?> DoGetJsonAsync<T>(string url, string bearer)
            where T : class
        {
            var msg = new HttpRequestMessage(HttpMethod.Get, url);
            if (!string.IsNullOrEmpty(bearer))
                msg.Headers.Authorization =
                    new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", bearer);

            var resp = await _http.SendAsync(msg);
            var text = await resp.Content.ReadAsStringAsync();
            if (!resp.IsSuccessStatusCode)
                throw new Exception($"鑾峰彇璧勬枡澶辫触锛圚TTP {(int)resp.StatusCode}锛?);

            return System.Text.Json.JsonSerializer.Deserialize<T>(text);
        }

        private static JsonNode? TryGetNode(string text)
        {
            try { return JsonNode.Parse(text); }
            catch { return null; }
        }
    }

    public class DeviceCodeInfo
    {
        public string DeviceCode { get; set; } = "";
        public string UserCode { get; set; } = "";
        public string VerificationUri { get; set; } = "";
        public int ExpiresIn { get; set; } = 900;
        public int Interval { get; set; } = 5;
    }

    public class MicrosoftLoginResult
    {
        public string Username { get; set; } = "";
        public string Uuid { get; set; } = "";
        public string AccessToken { get; set; } = "";
        public string RefreshToken { get; set; } = "";
    }

    public class MicrosoftAccessToken
    {
        public string AccessToken { get; set; } = "";
        public string RefreshToken { get; set; } = "";
    }

    public class XboxAuthResponse
    {
        [System.Text.Json.Serialization.JsonPropertyName("Token")]
        public string Token { get; set; } = "";

        [System.Text.Json.Serialization.JsonPropertyName("DisplayClaims")]
        public XboxDisplayClaims? DisplayClaims { get; set; }
    }

    public class XstsResponse
    {
        [System.Text.Json.Serialization.JsonPropertyName("Token")]
        public string Token { get; set; } = "";

        [System.Text.Json.Serialization.JsonPropertyName("DisplayClaims")]
        public XboxDisplayClaims? DisplayClaims { get; set; }
    }

    public class XboxDisplayClaims
    {
        [System.Text.Json.Serialization.JsonPropertyName("xui")]
        public List<XuiClaim>? Xui { get; set; }
    }

    public class XuiClaim
    {
        [System.Text.Json.Serialization.JsonPropertyName("uhs")]
        public string Uhs { get; set; } = "";

        [System.Text.Json.Serialization.JsonPropertyName("gtg")]
        public string Gtg { get; set; } = "";
    }

    public class MinecraftAuthResponse
    {
        [System.Text.Json.Serialization.JsonPropertyName("access_token")]
        public string AccessToken { get; set; } = "";
    }

    public class MinecraftProfile
    {
        [System.Text.Json.Serialization.JsonPropertyName("id")]
        public string Id { get; set; } = "";

        [System.Text.Json.Serialization.JsonPropertyName("name")]
        public string Name { get; set; } = "";
    }
}