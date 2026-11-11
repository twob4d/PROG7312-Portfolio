using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartX.Contracts;
using SmartX.Services;

namespace SmartX.Controllers;

[ApiController]
[Authorize]
[Route("api/telemetry/batches")]
public sealed class TelemetryController(TelemetryService telemetry) : ControllerBase
{
    [HttpGet]
    public IActionResult Get() => Ok(telemetry.GetJaggedBatchSnapshot());

    [HttpPost("/api/telemetry")]
    [Authorize(Policy = "Operator")]
    [RequestSizeLimit(16_384)]
    public IActionResult Ingest(TelemetryReadingRequest request)
    {
        try { return Ok(telemetry.Ingest(request)); }
        catch (ArgumentException exception) { return BadRequest(new GatewayError(exception.Message)); }
    }
}
