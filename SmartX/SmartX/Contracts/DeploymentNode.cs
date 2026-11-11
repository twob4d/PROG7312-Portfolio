namespace SmartX.Contracts;

public record DeploymentNode(string Name, string Type, DeploymentNode[] Children)
{
    public Guid? SensorId { get; init; }
}
