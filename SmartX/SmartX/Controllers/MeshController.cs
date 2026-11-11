using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartX.Contracts;
using SmartX.Domain;
using SmartX.Services;

namespace SmartX.Controllers;

[ApiController]
[Authorize]
[Route("api/mesh")]
public sealed class MeshController(TelemetryService telemetry) : ControllerBase
{
    [HttpGet]
    public IActionResult Get([FromQuery] string? target, [FromQuery] string? offline)
    {
        bool demo = User.HasClaim("method", "guest");
        SensorDevice[] sensors = telemetry.GetSensors(demo);
        SensorDevice? Resolve(string? identifier) => string.IsNullOrWhiteSpace(identifier) ? null : sensors.FirstOrDefault(s =>
            s.MacAddress.Equals(identifier, StringComparison.OrdinalIgnoreCase) ||
            s.Id.ToString().Equals(identifier, StringComparison.OrdinalIgnoreCase) ||
            s.Id.ToString("N").Equals(identifier, StringComparison.OrdinalIgnoreCase));
        SensorDevice? selected = Resolve(target);
        SensorDevice? failed = Resolve(offline);
        if (!string.IsNullOrWhiteSpace(target) && selected is null)
            return NotFound(new GatewayError("The selected sensor is not registered."));
        if (!string.IsNullOrWhiteSpace(offline) && failed is null)
            return NotFound(new GatewayError("The outage sensor is not registered."));
        return Ok(MeshGraph.Build(sensors, selected?.Id, failed?.Id));
    }

    [HttpGet("history/{sensorId:guid}")]
    public IActionResult History(Guid sensorId, [FromQuery] DateTimeOffset? from,
        [FromQuery] DateTimeOffset? to, [FromQuery] int limit = 50)
    {
        bool demo = User.HasClaim("method", "guest");
        if (!telemetry.GetSensors(demo).Any(s => s.Id == sensorId))
            return NotFound(new GatewayError("The selected sensor is not registered."));
        if (from > to) return BadRequest(new GatewayError("Start must be before end."));
        if (limit is < 1 or > 500) return BadRequest(new GatewayError("Limit must be between 1 and 500."));
        return Ok(telemetry.GetSensorHistory(sensorId, from, to, limit, demo));
    }
}
