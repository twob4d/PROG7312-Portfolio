using System.Net;
using System.Text.Json;
using SmartX.Contracts;

namespace SmartX.Services.Authentication;

public sealed class FirebaseAuthenticationService(IConfiguration configuration, IHttpClientFactory clients)
{
    private string ApiKey => configuration["Authentication:Firebase:WebApiKey"] ?? "";
    private string ProjectId => configuration["Authentication:Firebase:ProjectId"] ?? "";
    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(ProjectId);
    private string AuthDomain => string.IsNullOrWhiteSpace(configuration["Authentication:Firebase:AuthDomain"])
        ? $"{ProjectId}.firebaseapp.com" : configuration["Authentication:Firebase:AuthDomain"]!;
    public FirebaseWebConfiguration? WebConfiguration => IsConfigured
        ? new(ApiKey, AuthDomain,
            ProjectId, configuration["Authentication:Firebase:AppId"] ?? "")
        : null;

    public async Task<GatewayUser?> SignInAsync(string? email, string? password, CancellationToken cancellationToken)
    {
        RequireConfiguration();
        if (!ValidCredentials(email, password)) return null;
        using JsonDocument? result = await SendAsync("accounts:signInWithPassword",
            new { email = email!.Trim(), password, returnSecureToken = true }, cancellationToken);
        return result is null ? null : ReadUser(result.RootElement, "firebase");
    }

    public async Task<GatewayUser?> VerifyGoogleAsync(string? token, CancellationToken cancellationToken)
    {
        RequireConfiguration();
        if (token is not { Length: > 0 and < 16384 }) return null;
        using JsonDocument? result = await SendAsync("accounts:lookup", new { idToken = token }, cancellationToken);
        if (result is null) return null;
        try
        {
            string payload = token.Split('.')[1].Replace('-', '+').Replace('_', '/');
            payload = payload.PadRight((payload.Length + 3) / 4 * 4, '=');
            using JsonDocument claims = JsonDocument.Parse(Convert.FromBase64String(payload));
            JsonElement root = claims.RootElement;
            if (root.GetProperty("aud").GetString() != ProjectId ||
                root.GetProperty("iss").GetString() != $"https://securetoken.google.com/{ProjectId}" ||
                root.GetProperty("exp").GetInt64() <= DateTimeOffset.UtcNow.ToUnixTimeSeconds() ||
                root.GetProperty("firebase").GetProperty("sign_in_provider").GetString() != "google.com")
                return null;
            JsonElement user = result.RootElement.GetProperty("users")[0];
            if (user.GetProperty("localId").GetString() != root.GetProperty("sub").GetString()) return null;
            if (user.TryGetProperty("disabled", out JsonElement disabled) && disabled.GetBoolean()) return null;
            return ReadUser(user, "google");
        }
        catch (Exception exception) when (exception is JsonException or FormatException or KeyNotFoundException
            or IndexOutOfRangeException or InvalidOperationException)
        {
            return null;
        }
    }

    public async Task<GatewayUser?> RegisterAsync(FirebaseAccountRequest request, CancellationToken cancellationToken)
    {
        RequireConfiguration();
        if (!ValidCredentials(request.Email, request.Password)) return null;
        using JsonDocument? result = await SendAsync("accounts:signUp",
            new { email = request.Email.Trim(), password = request.Password, returnSecureToken = true }, cancellationToken);
        return result is null ? null : ReadUser(result.RootElement, "firebase");
    }

    public async Task SendResetAsync(string email, CancellationToken cancellationToken)
    {
        RequireConfiguration();
        if (string.IsNullOrWhiteSpace(email) || email.Length > 254)
            throw new ArgumentException("Enter your email address.");
        using JsonDocument? result = await SendAsync("accounts:sendOobCode",
            new { requestType = "PASSWORD_RESET", email = email.Trim() }, cancellationToken);
    }

    private async Task<JsonDocument?> SendAsync(string action, object payload, CancellationToken cancellationToken)
    {
        HttpClient client = clients.CreateClient("Firebase");
        Uri endpoint = new(client.BaseAddress!, $"./{action}?key={Uri.EscapeDataString(ApiKey)}");
        using HttpResponseMessage response = await client.PostAsJsonAsync(endpoint, payload, cancellationToken);
        if (response.StatusCode == HttpStatusCode.BadRequest) return null;
        response.EnsureSuccessStatusCode();
        return await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken),
            cancellationToken: cancellationToken);
    }

    private void RequireConfiguration()
    {
        if (!IsConfigured) throw new FirebaseNotConfiguredException();
    }

    private static bool ValidCredentials(string? email, string? password) =>
        email is { Length: > 0 and <= 254 } && password is { Length: > 0 and <= 256 };

    private static GatewayUser ReadUser(JsonElement user, string method) =>
        new(user.GetProperty("localId").GetString()!, user.GetProperty("email").GetString()!, method);
}
