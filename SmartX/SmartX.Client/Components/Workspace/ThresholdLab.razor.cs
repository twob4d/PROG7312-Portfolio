using Microsoft.AspNetCore.Components;
using SmartX.Contracts;

namespace SmartX.Client.Components.Workspace;

public partial class ThresholdLab
{
    [Parameter, EditorRequired] public DashboardSnapshot Snapshot { get; set; } = default!;
    private int ScenarioThreshold = 700;
    private int MaximumThreshold = 2_500;
    private bool ScenarioTriggered => Snapshot.AggregatePower > ScenarioThreshold;

    protected override void OnParametersSet()
    {

        int requiredMaximum = (int)(Math.Ceiling(Snapshot.AggregatePower * 1.5 / 500) * 500);
        MaximumThreshold = Math.Max(MaximumThreshold, requiredMaximum);
    }
}
