using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartX.Contracts;
using SmartX.Services;

namespace SmartX.Controllers;

[ApiController]
[Authorize]
[Route("api/sensors")]
public sealed class SensorsController(SensorRegistry registry, TelemetryService telemetry) : ControllerBase
{
    [HttpGet]
    public IActionResult Get() => Ok(telemetry.GetSensors(User.HasClaim("method", "guest")));

    [HttpPost]
    [Authorize(Policy = "Operator")]
    public IActionResult Register(CreateSensorRequest request)
    {
        try
        {
            SensorDevice sensor = registry.Register(request);
            return Created($"/api/sensors/{sensor.Id}", sensor);
        }
        catch (DuplicateSensorException exception) { return Conflict(new GatewayError(exception.Message)); }
        catch (ArgumentException exception) { return BadRequest(new GatewayError(exception.Message)); }
    }
}
