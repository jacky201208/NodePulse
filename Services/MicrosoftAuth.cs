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
        private const string DefaultClientId = "";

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

                try
                {
                    var secretsPath = Path.Combine(
                        NodePulse.Helpers.PathHelper.LauncherDirectory, "secrets.json");
                    if (File.Exists(secretsPath))
                    {
                        var node = JsonNode.Parse(File.ReadAllText(secretsPath));
                        var id = node?["azure_client_id"]?.GetValue<string>();
                        if (!string.IsNullOrWhiteSpace(id))
                            return id.Trim();
                    }
                }
                catch { }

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
                    return (null, "未配置微软登录 Client ID，请设置环境变量 NODEPULSE_AZURE_CLIENT_ID");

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
                    return (null, desc ?? $"获取设备码失败（HTTP {(int)resp.StatusCode}）");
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
                return (null, "请求超时，请检查网络");
            }
            catch (HttpRequestException ex)
            {
                return (null, $"网络错误：{ex.Message}");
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
                    return (null, "授权已过期，请重新登录", true);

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
                            return (null, "用户拒绝了授权", true);

                        if (err == "expired_token")
                            return (null, "授权已过期，请重新登录", true);

                        var desc = node?["error_description"]?.GetValue<string>();
                        return (null, desc ?? $"登录失败（HTTP {(int)resp.StatusCode}）", true);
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
                    return (null, $"网络错误：{ex.Message}", true);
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
                    return (null, "无法解析 Xbox 身份标识", true);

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
                    return (null, "无法获取游戏服务授权（请确认该账号已购买 Minecraft）", true);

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
                    return (null, "无法登录 Minecraft 服务", true);

                var profile = await DoGetJsonAsync<MinecraftProfile>
                    (MinecraftProfile, mc.AccessToken);

                if (profile == null || string.IsNullOrEmpty(profile.Name))
                    return (null, "未找到游戏角色，请先购买并创建角色", true);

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
                            throw new Exception("该账号未购买 Minecraft Java 版，请先购买游戏");
                        case 2148916238:
                            throw new Exception("无法登录 Minecraft，请确认已购买 Java 版并绑定到微软账号");
                        case 2148916235:
                            throw new Exception("您所在的地区无法使用该服务");
                        default:
                            throw new Exception($"Xbox 登录被拒绝（错误码 {xerr}）");
                    }
                }

                var desc = errNode?["error_description"]?.GetValue<string>();
                if (!string.IsNullOrEmpty(desc))
                    throw new Exception(desc);

                throw new Exception($"登录失败（HTTP {(int)resp.StatusCode}）");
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
                throw new Exception($"获取资料失败（HTTP {(int)resp.StatusCode}）");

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