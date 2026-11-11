using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using SmartX.Contracts;

namespace SmartX.Authentication;

public sealed class GatewayAntiforgeryFilter(IAntiforgery antiforgery) : IAsyncAuthorizationFilter
{
    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        string method = context.HttpContext.Request.Method;
        if (HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method)) return;
        if (!context.HttpContext.Request.Headers.TryGetValue("X-CSRF-TOKEN", out var token) ||
            token.Count != 1 || string.IsNullOrWhiteSpace(token[0]))
        {
            context.Result = new BadRequestObjectResult(new GatewayError("Your form session expired. Refresh and try again."));
            return;
        }
        try
        {
            await antiforgery.ValidateRequestAsync(context.HttpContext);
        }
        catch (AntiforgeryValidationException)
        {
            context.Result = new BadRequestObjectResult(new GatewayError("Your form session expired. Refresh and try again."));
        }
    }
}
