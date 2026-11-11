using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SmartX.Contracts;
using SmartX.Services.Authentication;

namespace SmartX.Controllers;

[ApiController]
[Route("api/auth")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AuthenticationController(
    FirebaseAuthenticationService firebase,
    ApiKeyVerifier apiKeys,
    GatewaySessionService sessions,
    IAntiforgery antiforgery,
    IConfiguration configuration) : ControllerBase
{
    private bool GuestEnabled => configuration.GetValue("Authentication:Guest:Enabled", true);

    [HttpGet("session")]
    public IActionResult Session() => Ok(new GatewaySession(
        sessions.GetUser(User), antiforgery.GetAndStoreTokens(HttpContext).RequestToken!,
        firebase.IsConfigured, apiKeys.IsConfigured, GuestEnabled, firebase.WebConfiguration));

    [HttpPost("login")]
    [EnableRateLimiting("sign-in")]
    public async Task<IActionResult> Login(GatewayLoginRequest request, CancellationToken cancellationToken)
    {
        try
        {
            GatewayUser? user = request.Method switch
            {
                "firebase" => await firebase.SignInAsync(request.Email, request.Password, cancellationToken),
                "google" => await firebase.VerifyGoogleAsync(request.IdToken, cancellationToken),
                "api-key" => apiKeys.Verify(ReadApiKey(request)),
                "guest" when GuestEnabled => new GatewayUser(Guid.NewGuid().ToString(), "Guest explorer", "guest"),
                _ => null
            };
            if (user is null) return Unauthorized(new GatewayError("The credentials were not accepted. Check your details and try again."));
            await sessions.SignInAsync(HttpContext, user);
            return Ok(user);
        }
        catch (FirebaseNotConfiguredException exception) { return StatusCode(503, new GatewayError(exception.Message)); }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        { return StatusCode(503, new GatewayError("Firebase could not be reached. Please try again shortly.")); }
    }

    [HttpPost("register")]
    [EnableRateLimiting("sign-in")]
    public async Task<IActionResult> Register(FirebaseAccountRequest request, CancellationToken cancellationToken)
    {
        try
        {
            GatewayUser? user = await firebase.RegisterAsync(request, cancellationToken);
            if (user is null) return BadRequest(new GatewayError("Registration was not accepted. Check your email and password or use Reset access."));
            await sessions.SignInAsync(HttpContext, user);
            return Ok(user);
        }
        catch (FirebaseNotConfiguredException exception) { return StatusCode(503, new GatewayError(exception.Message)); }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        { return StatusCode(503, new GatewayError("Firebase could not be reached. Please try again shortly.")); }
    }

    [HttpPost("reset")]
    [EnableRateLimiting("sign-in")]
    public async Task<IActionResult> Reset(FirebaseAccountRequest request, CancellationToken cancellationToken)
    {
        try
        {
            await firebase.SendResetAsync(request.Email, cancellationToken);
            return Ok(new { message = "If the account exists, a password reset email has been requested." });
        }
        catch (FirebaseNotConfiguredException exception) { return StatusCode(503, new GatewayError(exception.Message)); }
        catch (ArgumentException exception) { return BadRequest(new GatewayError(exception.Message)); }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        { return StatusCode(503, new GatewayError("Firebase could not be reached. Please try again shortly.")); }
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout()
    {
        await sessions.SignOutAsync(HttpContext);
        return NoContent();
    }

    private string? ReadApiKey(GatewayLoginRequest request)
    {
        string authorization = Request.Headers.Authorization.ToString();
        return authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? authorization["Bearer ".Length..].Trim()
            : request.ApiKey;
    }
}
