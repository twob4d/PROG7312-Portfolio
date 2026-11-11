namespace SmartX.Contracts;

public record DeploymentTraceStep(
    string Name,
    string Type,
    int Depth,
    string Path,
    bool Valid,
    string Message);
