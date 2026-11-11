using Microsoft.JSInterop;
using SmartX.Contracts;

namespace SmartX.Client.Services;

public sealed class GoogleSignInService(IJSRuntime javascript) : IAsyncDisposable
{
    private IJSObjectReference? _module;

    public async Task PrepareAsync(FirebaseWebConfiguration? configuration)
    {
        if (configuration is null) return;
        _module ??= await javascript.InvokeAsync<IJSObjectReference>("import", "./js/firebase-auth.js");
        await _module.InvokeVoidAsync("prepare", configuration);
    }

    public async Task<string> SignInAsync(FirebaseWebConfiguration? configuration)
    {
        if (configuration is null)
            throw new GatewayApiException("Firebase setup is required before Google sign-in can be used.");
        if (_module is null) await PrepareAsync(configuration);
        try { return await _module!.InvokeAsync<string>("signIn"); }
        catch (JSException exception)
        {
            string details = exception.Message;
            if (details.Contains("auth/unauthorized-domain", StringComparison.OrdinalIgnoreCase))
                throw new GatewayApiException("Google sign-in is blocked for this site. Add localhost to Firebase Authentication > Settings > Authorized domains, then open the app using http://localhost:5048.");
            if (details.Contains("auth/popup-blocked", StringComparison.OrdinalIgnoreCase))
                throw new GatewayApiException("Google sign-in popup was blocked. Allow popups for localhost:5048 and try again.");
            if (details.Contains("auth/operation-not-allowed", StringComparison.OrdinalIgnoreCase))
                throw new GatewayApiException("Google sign-in is disabled in Firebase. Enable Google under Firebase Authentication > Sign-in method, then try again.");
            if (details.Contains("auth/popup-closed-by-user", StringComparison.OrdinalIgnoreCase) ||
                details.Contains("auth/cancelled-popup-request", StringComparison.OrdinalIgnoreCase))
                throw new GatewayApiException("The Google sign-in window was closed before authentication completed. Try again and finish the Google prompt.");
            throw new GatewayApiException("Google sign-in did not complete. Allow the popup, check Firebase's Google provider and authorized domains, then try again.");
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_module is not null) await _module.DisposeAsync();
    }
}
