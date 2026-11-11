using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using SmartX.Authentication;
using SmartX.Contracts;

namespace SmartX.Services.Authentication;

public sealed class GatewaySessionService
{
    public GatewayUser? GetUser(ClaimsPrincipal principal) =>
        principal.Identity?.IsAuthenticated == true
            ? new GatewayUser(principal.FindFirstValue(ClaimTypes.NameIdentifier)!,
                principal.Identity.Name!, principal.FindFirstValue("method")!)
            : null;

    public async Task SignInAsync(HttpContext context, GatewayUser user)
    {
        await context.SignOutAsync(GatewayAuthentication.Scheme);
        var identity = new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, user.Id),
            new Claim(ClaimTypes.Name, user.DisplayName),
            new Claim("method", user.Method)
        ], GatewayAuthentication.Scheme);
        await context.SignInAsync(GatewayAuthentication.Scheme, new ClaimsPrincipal(identity),
            new AuthenticationProperties
            {
                IsPersistent = false,
                ExpiresUtc = DateTimeOffset.UtcNow.AddMinutes(30),
                AllowRefresh = false
            });
    }

    public Task SignOutAsync(HttpContext context) => context.SignOutAsync(GatewayAuthentication.Scheme);
}
