using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Windows.Data.Json;

namespace BedrockLauncher.Services
{
    public sealed class DeviceCodeSession
    {
        public string UserCode { get; set; }
        public string DeviceCode { get; set; }
        public string VerificationUri { get; set; }
        public string QrUri { get; set; }
        public int IntervalSeconds { get; set; }
        public int ExpiresInSeconds { get; set; }
    }

    public sealed class AuthSession
    {
        public string Gamertag { get; set; }
        public string MinecraftName { get; set; }
        public string EntitlementSummary { get; set; }
    }

    public sealed class AuthResult
    {
        public bool Success { get; set; }
        public bool Pending { get; set; }
        public string Error { get; set; }
        public AuthSession Session { get; set; }
    }

    public sealed class MicrosoftAuth
    {
        // Official Minecraft launcher public client. A new Azure app cannot call
        // Minecraft Services until Mojang approves it, and this build cannot finish
        // that review. The owner can replace this ID with their own approved app.
        public const string ClientId = "00000000402b5328";
        private const string Scope = "service::user.auth.xboxlive.com::MBI_SSL";

        private static readonly HttpClient Http = CreateClient();

        private static HttpClient CreateClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("BedrockLauncherXbox/1.0");
            return client;
        }

        public async Task<DeviceCodeSession> StartDeviceCodeAsync()
        {
            var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                { "client_id", ClientId },
                { "scope", Scope },
                { "response_type", "device_code" }
            });

            var response = await Http.PostAsync("https://login.live.com/oauth20_connect.srf", form);
            var body = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException("Microsoft device code request failed: " + Summarize(body, (int)response.StatusCode));
            }

            var json = JsonObject.Parse(body);
            var userCode = json.GetNamedString("user_code", "");
            var deviceCode = json.GetNamedString("device_code", "");
            var verification = json.GetNamedString("verification_uri", "https://www.microsoft.com/link");
            if (string.IsNullOrEmpty(userCode) || string.IsNullOrEmpty(deviceCode))
            {
                throw new InvalidOperationException("Microsoft device code response was missing required fields.");
            }

            return new DeviceCodeSession
            {
                UserCode = userCode,
                DeviceCode = deviceCode,
                VerificationUri = verification,
                QrUri = "https://www.microsoft.com/link?otc=" + Uri.EscapeDataString(userCode),
                IntervalSeconds = Math.Max(5, (int)json.GetNamedNumber("interval", 5)),
                ExpiresInSeconds = (int)json.GetNamedNumber("expires_in", 900)
            };
        }

        public async Task<AuthResult> PollDeviceCodeAsync(DeviceCodeSession session, CancellationToken cancel)
        {
            var deadline = DateTime.UtcNow.AddSeconds(session.ExpiresInSeconds);
            var interval = session.IntervalSeconds;

            while (DateTime.UtcNow < deadline)
            {
                cancel.ThrowIfCancellationRequested();
                var poll = await RequestDeviceTokenAsync(session.DeviceCode);
                if (poll.Success)
                {
                    return poll;
                }
                if (!poll.Pending)
                {
                    return poll;
                }

                await Task.Delay(TimeSpan.FromSeconds(interval), cancel);
            }

            return Fail("The sign-in code expired. Start sign-in again.");
        }

        public async Task<AuthResult> TryRestoreAsync()
        {
            var refresh = CredentialStore.LoadRefreshToken();
            if (string.IsNullOrWhiteSpace(refresh))
            {
                return Fail("Sign in with a Microsoft account that owns Minecraft Bedrock.");
            }

            var token = await RefreshAsync(refresh);
            if (!token.Success)
            {
                CredentialStore.ClearRefreshToken();
                return token;
            }
            return token;
        }

        public void SignOut()
        {
            CredentialStore.ClearRefreshToken();
        }

        private async Task<AuthResult> RequestDeviceTokenAsync(string deviceCode)
        {
            var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                { "client_id", ClientId },
                { "grant_type", "urn:ietf:params:oauth:grant-type:device_code" },
                { "device_code", deviceCode }
            });

            var response = await Http.PostAsync("https://login.live.com/oauth20_token.srf", form);
            var body = await response.Content.ReadAsStringAsync();
            JsonObject json;
            try
            {
                json = JsonObject.Parse(body);
            }
            catch (Exception)
            {
                return Fail("Microsoft token response was not valid JSON.");
            }

            if (!response.IsSuccessStatusCode)
            {
                var error = json.GetNamedString("error", "");
                if (error == "authorization_pending")
                {
                    return new AuthResult { Pending = true };
                }
                if (error == "slow_down")
                {
                    return new AuthResult { Pending = true };
                }
                return Fail("Microsoft sign-in failed: " + Summarize(body, (int)response.StatusCode));
            }

            return await FinishMicrosoftLoginAsync(json);
        }

        private async Task<AuthResult> RefreshAsync(string refreshToken)
        {
            var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                { "client_id", ClientId },
                { "grant_type", "refresh_token" },
                { "refresh_token", refreshToken },
                { "scope", Scope }
            });

            var response = await Http.PostAsync("https://login.live.com/oauth20_token.srf", form);
            var body = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
            {
                return Fail("Saved sign-in expired. Sign in again.");
            }

            try
            {
                return await FinishMicrosoftLoginAsync(JsonObject.Parse(body));
            }
            catch (Exception ex)
            {
                return Fail(ex.Message);
            }
        }

        private async Task<AuthResult> FinishMicrosoftLoginAsync(JsonObject tokenJson)
        {
            var access = tokenJson.GetNamedString("access_token", "");
            var refresh = tokenJson.GetNamedString("refresh_token", "");
            if (string.IsNullOrEmpty(access))
            {
                return Fail("Microsoft did not return an access token.");
            }

            if (!string.IsNullOrEmpty(refresh))
            {
                CredentialStore.SaveRefreshToken(refresh);
            }

            try
            {
                var session = await VerifyOwnershipAsync(access);
                return new AuthResult { Success = true, Session = session };
            }
            catch (Exception ex)
            {
                CredentialStore.ClearRefreshToken();
                return Fail(ex.Message);
            }
        }

        private async Task<AuthSession> VerifyOwnershipAsync(string microsoftAccessToken)
        {
            var xbl = await PostJsonAsync(
                "https://user.auth.xboxlive.com/user/authenticate",
                "{\"Properties\":{\"AuthMethod\":\"RPS\",\"SiteName\":\"user.auth.xboxlive.com\",\"RpsTicket\":\"t=" +
                Escape(microsoftAccessToken) +
                "\"},\"RelyingParty\":\"http://auth.xboxlive.com\",\"TokenType\":\"JWT\"}");

            var xblToken = xbl.GetNamedString("Token", "");
            var userHash = ReadUserHash(xbl);
            if (string.IsNullOrEmpty(xblToken) || string.IsNullOrEmpty(userHash))
            {
                throw new InvalidOperationException("Xbox Live authentication did not return a token.");
            }

            var xsts = await PostJsonAsync(
                "https://xsts.auth.xboxlive.com/xsts/authorize",
                "{\"Properties\":{\"SandboxId\":\"RETAIL\",\"UserTokens\":[\"" + Escape(xblToken) +
                "\"]},\"RelyingParty\":\"rp://api.minecraftservices.com/\",\"TokenType\":\"JWT\"}");

            var xstsToken = xsts.GetNamedString("Token", "");
            var xstsHash = ReadUserHash(xsts);
            var gamertag = ReadClaim(xsts, "gtg");
            if (string.IsNullOrEmpty(gamertag))
            {
                gamertag = ReadClaim(xbl, "gtg");
            }
            if (string.IsNullOrEmpty(xstsToken) || string.IsNullOrEmpty(xstsHash))
            {
                throw new InvalidOperationException("XSTS authorization failed. This Microsoft account may not have an Xbox profile.");
            }

            var identity = "XBL3.0 x=" + xstsHash + ";" + xstsToken;
            var mc = await PostJsonAsync(
                "https://api.minecraftservices.com/authentication/login_with_xbox",
                "{\"identityToken\":\"" + Escape(identity) + "\"}");
            var mcToken = mc.GetNamedString("access_token", "");
            if (string.IsNullOrEmpty(mcToken))
            {
                throw new InvalidOperationException("Minecraft Services did not return an access token.");
            }

            var entitlements = await GetBearerAsync("https://api.minecraftservices.com/entitlements/mcstore", mcToken);
            var owned = ReadBedrockEntitlement(entitlements);
            if (owned == null)
            {
                throw new InvalidOperationException(
                    "This Microsoft account does not own Minecraft Bedrock, and it does not have a Minecraft or Game Pass entitlement that includes Bedrock. Offline and cracked accounts are not allowed.");
            }

            string minecraftName = null;
            try
            {
                var profile = await GetBearerAsync("https://api.minecraftservices.com/minecraft/profile", mcToken);
                minecraftName = profile.GetNamedString("name", "");
            }
            catch (Exception)
            {
            }

            return new AuthSession
            {
                Gamertag = string.IsNullOrEmpty(gamertag) ? "Xbox player" : gamertag,
                MinecraftName = minecraftName,
                EntitlementSummary = owned
            };
        }

        private static string ReadBedrockEntitlement(JsonObject json)
        {
            if (!json.HasKey("items") || json.GetNamedValue("items").ValueType != JsonValueType.Array)
            {
                return null;
            }

            string found = null;
            foreach (var item in json.GetNamedArray("items"))
            {
                if (item.ValueType != JsonValueType.Object)
                {
                    continue;
                }
                var name = item.GetObject().GetNamedString("name", "");
                if (name == "game_minecraft_bedrock" || name == "product_minecraft_bedrock")
                {
                    return "Minecraft Bedrock";
                }
                if (name == "game_minecraft" || name == "product_minecraft")
                {
                    found = "Minecraft entitlement that includes Bedrock";
                }
                else if ((name == "product_game_pass_ultimate" || name == "product_game_pass_pc") && found == null)
                {
                    found = "Game Pass entitlement that includes Minecraft";
                }
            }
            return found;
        }

        private static async Task<JsonObject> PostJsonAsync(string url, string json)
        {
            var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
            var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = content };
            request.Headers.TryAddWithoutValidation("Accept", "application/json");
            request.Headers.TryAddWithoutValidation("x-xbl-contract-version", "1");
            var response = await Http.SendAsync(request);
            var body = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException(DescribeServiceFailure(url, body, (int)response.StatusCode));
            }
            return JsonObject.Parse(body);
        }

        private static async Task<JsonObject> GetBearerAsync(string url, string token)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
            request.Headers.TryAddWithoutValidation("Accept", "application/json");
            var response = await Http.SendAsync(request);
            var body = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException(DescribeServiceFailure(url, body, (int)response.StatusCode));
            }
            return JsonObject.Parse(body);
        }

        private static string ReadUserHash(JsonObject root)
        {
            return ReadClaim(root, "uhs");
        }

        private static string ReadClaim(JsonObject root, string claim)
        {
            try
            {
                var claims = root.GetNamedObject("DisplayClaims");
                var xui = claims.GetNamedArray("xui");
                if (xui.Count == 0)
                {
                    return "";
                }
                return xui.GetObjectAt(0).GetNamedString(claim, "");
            }
            catch (Exception)
            {
                return "";
            }
        }

        private static string DescribeServiceFailure(string url, string body, int status)
        {
            if (url.IndexOf("xsts.auth.xboxlive.com", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                try
                {
                    var json = JsonObject.Parse(body);
                    var xerr = (long)json.GetNamedNumber("XErr", 0);
                    if (xerr == 2148916233)
                    {
                        return "This Microsoft account does not have an Xbox profile.";
                    }
                    if (xerr == 2148916238)
                    {
                        return "This child account must be added to a Microsoft family before it can sign in.";
                    }
                    if (xerr == 2148916227)
                    {
                        return "This account is banned from Xbox Live.";
                    }
                }
                catch (Exception)
                {
                }
            }

            if (url.IndexOf("login_with_xbox", StringComparison.OrdinalIgnoreCase) >= 0 && status == 403)
            {
                return "Minecraft Services refused this app registration. The launcher cannot skip sign-in.";
            }

            return "Service request failed (" + status + "): " + Summarize(body, status);
        }

        private static string Summarize(string body, int status)
        {
            if (string.IsNullOrWhiteSpace(body))
            {
                return "HTTP " + status;
            }
            try
            {
                var json = JsonObject.Parse(body);
                var error = json.GetNamedString("error", "");
                var description = json.GetNamedString("error_description", json.GetNamedString("errorMessage", ""));
                if (!string.IsNullOrEmpty(error) || !string.IsNullOrEmpty(description))
                {
                    return (error + " " + description).Trim();
                }
            }
            catch (Exception)
            {
            }
            return body.Length > 240 ? body.Substring(0, 240) : body;
        }

        private static string Escape(string value)
        {
            return (value ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
        }

        private static AuthResult Fail(string error)
        {
            return new AuthResult { Success = false, Error = error };
        }
    }
}
