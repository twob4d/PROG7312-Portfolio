namespace SmartX.Contracts;

public record TopologyResponse(
    DeploymentNode Root,
    DeploymentValidation Validation);
