using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartX.Contracts;
using SmartX.Services;

namespace SmartX.Controllers;

[ApiController]
[Authorize]
[Route("api/topology")]
public sealed class DeploymentController(DeploymentService deployment, DeploymentValidator validator) : ControllerBase
{
    [HttpGet]
    public IActionResult Get()
    {
        try
        {
            DeploymentNode root = deployment.GetDeploymentTree(User.HasClaim("method", "guest"));
            return Ok(new TopologyResponse(root, validator.Validate(root)));
        }
        catch (ArgumentException exception) { return Conflict(new GatewayError("Saved deployment locations need attention: " + exception.Message)); }
    }
}
