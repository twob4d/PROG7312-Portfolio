using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartX.Contracts;
using SmartX.Services;

namespace SmartX.Controllers;

[ApiController]
[Authorize]
[Route("api/dashboard")]
public sealed class DashboardController(TelemetryService telemetry) : ControllerBase
{
    [HttpGet]
    public IActionResult Get() => Ok(telemetry.CreateSnapshot(User.HasClaim("method", "guest")));
}
