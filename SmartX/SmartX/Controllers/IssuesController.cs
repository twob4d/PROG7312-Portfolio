using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartX.Contracts;
using SmartX.Services;

namespace SmartX.Controllers;

[ApiController]
[Authorize(Policy = "Operator")]
[Route("api/issues")]
public sealed class IssuesController(IssueService issues) : ControllerBase
{
    [HttpPost]
    public IActionResult Create(IssueRequest request) =>
        string.IsNullOrWhiteSpace(request.Title)
            ? BadRequest(new GatewayError("Issue title is required."))
            : Created("/api/issues", issues.Add(request.Title));
}
