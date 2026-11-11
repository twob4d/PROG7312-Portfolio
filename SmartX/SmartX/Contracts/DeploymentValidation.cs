namespace SmartX.Contracts;

public record DeploymentValidation(
    bool Valid,
    string Message,
    int NodesChecked,
    int MaxDepth,
    int UnsafeRoutes,
    List<DeploymentTraceStep> Trace,
    DateTimeOffset ValidatedAt);
