using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartX.Contracts;
using SmartX.Services;

namespace SmartX.Controllers;

[ApiController]
[Authorize]
[Route("api/command-stream")]
public sealed class CommandStreamController(CommandStreamService stream, TelemetryService telemetry) : ControllerBase
{
    [HttpGet]
    public IActionResult Get([FromQuery] string? query, [FromQuery] string? category, [FromQuery] string? alert)
    {
        if (User.HasClaim("method", "guest"))
        {
            DashboardSnapshot demo = telemetry.CreateSnapshot(true);
            SensorDevice[] devices = demo.Devices
                .Where(d => string.IsNullOrWhiteSpace(query) || d.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    d.MacAddress.Contains(query, StringComparison.OrdinalIgnoreCase) || d.Location.Contains(query, StringComparison.OrdinalIgnoreCase))
                .Where(d => string.IsNullOrWhiteSpace(category) || d.Category.Equals(category, StringComparison.OrdinalIgnoreCase))
                .Where(d => alert is null or "all" or "none").ToArray();
            var ids = devices.Select(d => d.Id).ToHashSet();
            return Ok(new CommandStreamSnapshot(devices, demo.DeviceReadings.Where(r => ids.Contains(r.SensorId))
                .Select(r => new StreamReading(r.SensorId, devices.First(d => d.Id == r.SensorId).Name, r)).ToArray(),
                [], [], [], 0, 0, false, 0));
        }
        return Ok(stream.Snapshot(query, category, alert));
    }

    [HttpPost("search")]
    [Authorize(Policy = "Operator")]
    public IActionResult Search([FromBody] StreamSearchRequest request)
    {
        stream.RecordSearch(request.Query, request.Category, request.Alert);
        return Ok(stream.Snapshot(request.Query, request.Category, request.Alert));
    }

    [HttpPost("commands")]
    [Authorize(Policy = "Operator")]
    public IActionResult Command(DeviceCommandRequest request)
    {
        try { return Ok(stream.Issue(request)); }
        catch (ArgumentException exception) { return BadRequest(new GatewayError(exception.Message)); }
    }

    [HttpPost("undo")]
    [Authorize(Policy = "Operator")]
    public IActionResult Undo()
    {
        try { return Ok(stream.Undo()); }
        catch (InvalidOperationException exception) { return BadRequest(new GatewayError(exception.Message)); }
    }

    [HttpPost("overrides/{deviceId:guid}/revert")]
    [Authorize(Policy = "Operator")]
    public IActionResult RevertOverride(Guid deviceId)
    {
        try { return Ok(stream.RevertTimedOverride(deviceId)); }
        catch (InvalidOperationException exception) { return BadRequest(new GatewayError(exception.Message)); }
    }
}
