using SmartX.Contracts;

namespace SmartX.Services;

public sealed class DeploymentService(SensorRegistry registry, DeploymentTreeBuilder builder)
{
    public DeploymentNode GetDeploymentTree(bool demo = false) => builder.Build(registry.GetSensors(demo));
}
