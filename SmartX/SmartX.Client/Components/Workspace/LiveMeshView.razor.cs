using System.Globalization;
using Microsoft.AspNetCore.Components;
using SmartX.Contracts;

namespace SmartX.Client.Components.Workspace;

public partial class LiveMeshView
{
    [Parameter, EditorRequired] public DashboardSnapshot Snapshot { get; set; } = default!;
    [Parameter] public List<SensorDevice> Sensors { get; set; } = [];
    [Parameter] public DateTime LastSync { get; set; }
    private MeshGroup[] Groups = [];
    private int Height => Math.Max(360, ((Groups.Length + 1) / 2) * 300 + 40);
    private int GatewayY => Height / 2;

    protected override void OnParametersSet() => Groups = Sensors
        .GroupBy(s => DeploymentLocation.Parse(s.Location)[0])
        .Select((g, i) => new MeshGroup(g.Key, g.ToArray(), i)).ToArray();

    private sealed record MeshGroup(string Name, SensorDevice[] Devices, int Index)
    {
        public bool Left => Index % 2 == 0;
        public int HubX => Left ? 390 : 810;
        public int DeviceX => Left ? 140 : 1060;
        public int Y => 170 + Index / 2 * 300;
        public int DeviceY(int index) => Y + (index * 2 - (Math.Min(Devices.Length, 3) - 1)) * 43;
    }

    private string HubRoute(MeshGroup group) => FormattableString.Invariant(
        $"M{group.HubX + (group.Left ? 80 : -80)} {group.Y} H{(group.Left ? 500 : 700)} V{GatewayY} H{(group.Left ? 520 : 680)}");
    private static string DeviceRoute(MeshGroup group, int index) => FormattableString.Invariant(
        $"M{group.DeviceX + (group.Left ? 110 : -110)} {group.DeviceY(index)} H{(group.Left ? 280 : 920)} V{group.Y} H{group.HubX + (group.Left ? -80 : 80)}");
    private static string[] LabelLines(string name)
    {
        if (name.Length <= 25) return [name];
        int split = name.LastIndexOf(' ', 25, 25);
        if (split < 8) split = 25;
        string remainder = name[split..].Trim();
        return [name[..split].Trim(), remainder.Length > 25 ? remainder[..24] + "…" : remainder];
    }
}
