using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using SmartX.Contracts;

namespace SmartX.Client.Services;

public sealed class GatewayApi(HttpClient http)
{
    public GatewaySession Session { get; private set; } = new(null, "", false, false, true, null);
    public event Action? SessionExpired;

    public async Task LoadSessionAsync()
    {
        Session = await GetAsync<GatewaySession>("api/auth/session");
    }

    public async Task LoginAsync(GatewayLoginRequest request)
    {
        using HttpResponseMessage response = await SendAsync(HttpMethod.Post, "api/auth/login",
            JsonContent.Create(request with { ApiKey = null }), request.Method == "api-key" ? request.ApiKey : null);
        await LoadSessionAsync();
    }

    public async Task LogoutAsync()
    {
        using HttpResponseMessage response = await SendAsync(HttpMethod.Post, "api/auth/logout");
        ClearSession();
    }

    public async Task<T> GetAsync<T>(string path)
    {
        using HttpResponseMessage response = await SendAsync(HttpMethod.Get, path);
        return await response.Content.ReadFromJsonAsync<T>()
            ?? throw new GatewayApiException("The gateway returned an empty response.");
    }

    public async Task PostAsync<T>(string path, T payload)
    {
        using HttpResponseMessage response = await SendAsync(HttpMethod.Post, path, JsonContent.Create(payload));
    }

    public async Task<TResult> PostAsync<TResult, TPayload>(string path, TPayload payload)
    {
        using HttpResponseMessage response = await SendAsync(HttpMethod.Post, path, JsonContent.Create(payload));
        return await response.Content.ReadFromJsonAsync<TResult>()
            ?? throw new GatewayApiException("The gateway returned an empty response.");
    }

    public async Task UploadAsync(Guid sensorId, Stream stream, string fileName)
    {
        using var content = new MultipartFormDataContent();
        content.Add(new StreamContent(stream), "file", fileName);
        using HttpResponseMessage response = await SendAsync(HttpMethod.Post, $"api/sensors/{sensorId}/files", content);
    }

    public string GatewayEndpoint => new Uri(http.BaseAddress!, "api").AbsoluteUri;

    public void ValidateEndpoint(string value)
    {
        if (!Uri.TryCreate(value.Trim().TrimEnd('/'), UriKind.Absolute, out Uri? endpoint) ||
            !Uri.Equals(endpoint, new Uri(GatewayEndpoint)))
            throw new GatewayApiException("Use this application's gateway endpoint: " + GatewayEndpoint);
    }

    public async Task RegisterAsync(FirebaseAccountRequest request)
    {
        await LoadSessionAsync();
        await PostAsync("api/auth/register", request);
        await LoadSessionAsync();
    }

    public async Task ResetPasswordAsync(string email)
    {
        await LoadSessionAsync();
        await PostAsync("api/auth/reset", new FirebaseAccountRequest(email));
    }

    public void ClearSession()
    {
        Session = Session with { User = null, CsrfToken = "" };
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, HttpContent? content = null, string? apiKey = null)
    {
        using var request = new HttpRequestMessage(method, path) { Content = content };
        if (apiKey is not null) request.Headers.Authorization = new("Bearer", apiKey);
        if (method != HttpMethod.Get)
        {
            request.Headers.Add("X-CSRF-TOKEN", Session.CsrfToken);
        }

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            throw new GatewayApiException("Cannot reach the gateway. Check the connection and try again.");
        }

        if (response.IsSuccessStatusCode)
        {
            return response;
        }

        string message = response.StatusCode == HttpStatusCode.TooManyRequests
            ? "Too many sign-in attempts. Wait one minute and try again."
            : "The gateway could not complete the request. Please try again.";

        if (response.StatusCode == HttpStatusCode.Unauthorized && path != "api/auth/login" && path != "api/auth/register")
        {
            ClearSession();
            SessionExpired?.Invoke();
            message = "Your session ended. Sign in again to continue.";
        }
        else if (response.StatusCode == HttpStatusCode.Forbidden)
        {
            message = "Guest mode is read-only. Sign in with Firebase or an API key to make changes.";
        }
        else
        {
            try
            {
                GatewayError? error = await response.Content.ReadFromJsonAsync<GatewayError>();
                if (!string.IsNullOrWhiteSpace(error?.Message)) message = error.Message;
            }
            catch (JsonException) { }
        }

        response.Dispose();
        throw new GatewayApiException(message);
    }
}
