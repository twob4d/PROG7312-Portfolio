using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;
using SmartX.Contracts;
using SmartX.Services;

namespace SmartX.Controllers;

[ApiController]
[Authorize(Policy = "Operator")]
[Route("api/sensors/{sensorId:guid}/files")]
public sealed class SensorAttachmentsController(SensorRegistry registry, SensorAttachmentService attachments) : ControllerBase
{
    [HttpGet]
    public IActionResult List(Guid sensorId) => registry.Find(sensorId) is null
        ? NotFound(new GatewayError("Sensor not found.")) : Ok(attachments.List(sensorId));

    [HttpGet("{fileId:guid}")]
    public async Task<IActionResult> Download(Guid sensorId, Guid fileId, CancellationToken token)
    {
        var file = attachments.Find(sensorId, fileId);
        if (file is null) return NotFound(new GatewayError("Attachment not found."));
        // Verify the complete encrypted file before starting a successful HTTP download.
        await attachments.CopyToAsync(file, Stream.Null, token);
        Response.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileNameStar = file.FileName }.ToString();
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "no-store";
        Response.ContentType = "application/octet-stream";
        Response.ContentLength = file.Size;
        await attachments.CopyToAsync(file, Response.Body, token);
        return new EmptyResult();
    }

    [HttpPost]
    [RequestSizeLimit(5_100_000)]
    [DisableFormBinding]
    public async Task<IActionResult> Upload(Guid sensorId, CancellationToken token)
    {
        if (registry.Find(sensorId) is null) return NotFound(new GatewayError("Sensor not found."));
        if (!MediaTypeHeaderValue.TryParse(Request.ContentType, out var media) || !media.MediaType.Equals("multipart/form-data"))
            return BadRequest(new GatewayError("Use multipart form data."));
        string? boundary = HeaderUtilities.RemoveQuotes(media.Boundary).Value;
        if (string.IsNullOrWhiteSpace(boundary) || boundary.Length > 128)
            return BadRequest(new GatewayError("Invalid multipart boundary."));
        try
        {
            var reader = new MultipartReader(boundary, Request.Body) { BodyLengthLimit = 5_000_001 };
            var section = await reader.ReadNextSectionAsync(token);
            if (section is null || !ContentDispositionHeaderValue.TryParse(section.ContentDisposition, out var disposition) ||
                (!disposition.FileName.HasValue && !disposition.FileNameStar.HasValue))
                return BadRequest(new GatewayError("Select one file to upload."));
            string name = HeaderUtilities.RemoveQuotes(disposition.FileNameStar.HasValue ? disposition.FileNameStar : disposition.FileName).Value ?? "attachment";
            return Ok(await attachments.AttachAsync(sensorId, section.Body, name, section.ContentType ?? "application/octet-stream", token));
        }
        catch (InvalidDataException exception) { return BadRequest(new GatewayError(exception.Message)); }
    }
}
