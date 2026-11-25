using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Satchel.Core;

namespace Satchel.Services.Mail;

/// <summary>The Google app you registered (a "Desktop app" OAuth client): its id and secret.</summary>
public sealed class GoogleApp
{
    public string ClientId { get; set; } = "";
    public string ClientSecret { get; set; } = "";
    public bool IsSet => ClientId.Trim().Length > 0;

    /// <summary>Reads the JSON file Google gives you ("client_secret_….json"): {"installed": {"client_id", "client_secret"}}.</summary>
    public static GoogleApp? FromJson(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            JsonElement section = root.TryGetProperty("installed", out var i) ? i : root.TryGetProperty("web", out var w) ? w : root;
            string Str(string name) => section.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            var app = new GoogleApp { ClientId = Str("client_id"), ClientSecret = Str("client_secret") };
            return app.IsSet ? app : null;
        }
        catch (JsonException) { return null; }
    }
}

/// <summary>Tokens for one account: the long-lived refresh token, plus the current access token (memory only).</summary>
public sealed class GoogleTokens
{
    public string RefreshToken { get; set; } = "";
    public string Scope { get; set; } = "";
    public DateTime IssuedAt { get; set; } = DateTime.Now;
}

/// <summary>Google refused the saved sign-in (revoked, expired after 7 days in testing mode, password changed).</summary>
public sealed class GoogleSignInExpiredException(string message) : Exception(message);

/// <summary>
/// Signing in to Google the way Google wants desktop apps to: your normal browser opens Google's page, and the answer comes
/// back to a one-time address on this PC (http://127.0.0.1:port), protected by PKCE. Satchel never sees your password.
/// Only the refresh token is kept — encrypted, like the vault.
/// </summary>
public static class GoogleAuth
{
    public const string Scope = "https://www.googleapis.com/auth/gmail.modify";
    private const string AuthEndpoint = "https://accounts.google.com/o/oauth2/v2/auth";
    private const string TokenEndpoint = "https://oauth2.googleapis.com/token";
    private const string RevokeEndpoint = "https://oauth2.googleapis.com/revoke";

    internal static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var http = new HttpClient(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All, PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
        {
            Timeout = TimeSpan.FromSeconds(60)
        };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"Satchel/{AppInfo.Version}");
        return http;
    }

    /// <summary>
    /// Opens Google's sign-in in the browser and waits (up to 5 minutes) for the answer. Returns the tokens and an access
    /// token to use straight away. <paramref name="loginHint"/> pre-selects an address (signing in again).
    /// </summary>
    public static async Task<(GoogleTokens Tokens, string AccessToken, DateTime Expires)> SignInAsync(GoogleApp app, string? loginHint, CancellationToken ct)
    {
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(48));
        var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var state = Base64Url(RandomNumberGenerator.GetBytes(16));

        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var redirect = $"http://127.0.0.1:{port}/";

        var url = AuthEndpoint + "?" + Query(new()
        {
            ["client_id"] = app.ClientId.Trim(),
            ["redirect_uri"] = redirect,
            ["response_type"] = "code",
            ["scope"] = Scope,
            ["code_challenge"] = challenge,
            ["code_challenge_method"] = "S256",
            ["state"] = state,
            ["access_type"] = "offline",
            // Always the consent screen (so a refresh token comes back) and the account chooser (for a second account).
            ["prompt"] = "consent select_account",
            ["login_hint"] = loginHint ?? "",
        });
        Behaviors.UiCommands.OpenLink(url);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        string? code = null, error = null;
        while (code == null && error == null)
        {
            using var client = await listener.AcceptTcpClientAsync(timeout.Token);
            await using var stream = client.GetStream();
            var request = await ReadRequestLineAsync(stream, timeout.Token);
            // GET /?state=…&code=…&scope=… HTTP/1.1
            var target = request.Split(' ').ElementAtOrDefault(1) ?? "";
            var q = ParseQuery(target.Contains('?') ? target[(target.IndexOf('?') + 1)..] : "");
            if (!q.ContainsKey("code") && !q.ContainsKey("error"))
            {
                // A browser asking for /favicon.ico and the like.
                await RespondAsync(stream, 404, "", timeout.Token);
                continue;
            }
            if (q.GetValueOrDefault("state") != state) error = "The answer from Google didn't match this sign-in (try again).";
            else if (q.TryGetValue("error", out var e)) error = e == "access_denied" ? "You didn't allow access (or your address isn't one of the app's test users)." : "Google said: " + e;
            else code = q["code"];
            await RespondAsync(stream, 200, ResultPage(error == null), timeout.Token);
        }
        if (error != null) throw new InvalidOperationException(error);

        var form = new Dictionary<string, string>
        {
            ["client_id"] = app.ClientId.Trim(),
            ["code"] = code!,
            ["code_verifier"] = verifier,
            ["grant_type"] = "authorization_code",
            ["redirect_uri"] = redirect,
        };
        if (app.ClientSecret.Trim().Length > 0) form["client_secret"] = app.ClientSecret.Trim();
        using var response = await Http.PostAsync(TokenEndpoint, new FormUrlEncodedContent(form), ct);
        var json = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException("Google didn't accept the sign-in: " + ErrorOf(json));
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var refresh = root.TryGetProperty("refresh_token", out var r) ? r.GetString() ?? "" : "";
        if (refresh.Length == 0) throw new InvalidOperationException("Google didn't hand out a lasting sign-in (no refresh token). Remove Satchel's access in your Google account and try again.");
        var access = root.GetProperty("access_token").GetString() ?? "";
        var expires = DateTime.Now.AddSeconds(root.TryGetProperty("expires_in", out var x) ? x.GetDouble() : 3600) - TimeSpan.FromMinutes(1);
        var scope = root.TryGetProperty("scope", out var sc) ? sc.GetString() ?? "" : "";
        if (!scope.Contains("gmail.modify", StringComparison.Ordinal))
            throw new InvalidOperationException("Satchel needs the box \"Read, compose and send email\" ticked on Google's page — try again and tick it.");
        return (new GoogleTokens { RefreshToken = refresh, Scope = scope, IssuedAt = DateTime.Now }, access, expires);
    }

    /// <summary>A fresh access token from the refresh token (they last an hour).</summary>
    public static async Task<(string AccessToken, DateTime Expires)> RefreshAsync(GoogleApp app, GoogleTokens tokens, CancellationToken ct)
    {
        var form = new Dictionary<string, string>
        {
            ["client_id"] = app.ClientId.Trim(),
            ["refresh_token"] = tokens.RefreshToken,
            ["grant_type"] = "refresh_token",
        };
        if (app.ClientSecret.Trim().Length > 0) form["client_secret"] = app.ClientSecret.Trim();
        using var response = await Http.PostAsync(TokenEndpoint, new FormUrlEncodedContent(form), ct);
        var json = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            var err = ErrorOf(json);
            if (err.Contains("invalid_grant", StringComparison.OrdinalIgnoreCase) || err.Contains("unauthorized_client", StringComparison.OrdinalIgnoreCase))
                throw new GoogleSignInExpiredException("Google ended this sign-in (in testing mode it lasts 7 days). Sign in again.");
            throw new HttpRequestException("Couldn't renew the Google sign-in: " + err);
        }
        using var doc = JsonDocument.Parse(json);
        var access = doc.RootElement.GetProperty("access_token").GetString() ?? "";
        var expires = DateTime.Now.AddSeconds(doc.RootElement.TryGetProperty("expires_in", out var x) ? x.GetDouble() : 3600) - TimeSpan.FromMinutes(1);
        return (access, expires);
    }

    /// <summary>Ends Satchel's access to the account at Google (removing an account).</summary>
    public static async Task RevokeAsync(GoogleTokens tokens)
    {
        try
        {
            using var _ = await Http.PostAsync(RevokeEndpoint, new FormUrlEncodedContent(new Dictionary<string, string> { ["token"] = tokens.RefreshToken }));
        }
        catch { /* offline: the account is removed here anyway */ }
    }

    private static string ErrorOf(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var e = root.TryGetProperty("error", out var err) ? (err.ValueKind == JsonValueKind.String ? err.GetString() : err.ToString()) : "";
            var d = root.TryGetProperty("error_description", out var desc) ? desc.GetString() : "";
            return string.Join(": ", new[] { e, d }.Where(s => !string.IsNullOrEmpty(s)));
        }
        catch { return json.Length > 200 ? json[..200] : json; }
    }

    private static async Task<string> ReadRequestLineAsync(Stream stream, CancellationToken ct)
    {
        var buffer = new byte[8192];
        var sb = new StringBuilder();
        while (!sb.ToString().Contains("\r\n\r\n") && sb.Length < 32_000)
        {
            int n = await stream.ReadAsync(buffer, ct);
            if (n <= 0) break;
            sb.Append(Encoding.ASCII.GetString(buffer, 0, n));
        }
        var text = sb.ToString();
        int end = text.IndexOf("\r\n", StringComparison.Ordinal);
        return end >= 0 ? text[..end] : text;
    }

    private static async Task RespondAsync(Stream stream, int status, string html, CancellationToken ct)
    {
        var body = Encoding.UTF8.GetBytes(html);
        var head = Encoding.ASCII.GetBytes($"HTTP/1.1 {status} {(status == 200 ? "OK" : "Not Found")}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\nConnection: close\r\nCache-Control: no-store\r\n\r\n");
        await stream.WriteAsync(head, ct);
        await stream.WriteAsync(body, ct);
        await stream.FlushAsync(ct);
    }

    private static string ResultPage(bool ok) => $$"""
<!doctype html><html><head><meta charset="utf-8"><title>Satchel</title>
<style>body{font:16px "Segoe UI",sans-serif;background:#f6f7f9;color:#1f2328;display:flex;align-items:center;justify-content:center;height:100vh;margin:0}
div{background:#fff;border:1px solid #e3e6ea;border-radius:14px;padding:28px 34px;max-width:440px;text-align:center}h1{font-size:20px;margin:0 0 8px}</style></head>
<body><div><h1>{{(ok ? "You're signed in" : "Sign-in didn't finish")}}</h1><p>{{(ok ? "You can close this tab and go back to Satchel." : "Go back to Satchel to see what happened.")}}</p></div></body></html>
""";

    private static string Query(Dictionary<string, string> values) =>
        string.Join("&", values.Where(kv => kv.Value.Length > 0).Select(kv => kv.Key + "=" + Uri.EscapeDataString(kv.Value)));

    private static Dictionary<string, string> ParseQuery(string query)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var part in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = part.IndexOf('=');
            var key = Uri.UnescapeDataString((eq < 0 ? part : part[..eq]).Replace('+', ' '));
            var value = eq < 0 ? "" : Uri.UnescapeDataString(part[(eq + 1)..].Replace('+', ' '));
            result[key] = value;
        }
        return result;
    }

    public static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static byte[] FromBase64Url(string s)
    {
        s = s.Replace('-', '+').Replace('_', '/');
        switch (s.Length % 4) { case 2: s += "=="; break; case 3: s += "="; break; }
        return Convert.FromBase64String(s);
    }
}
