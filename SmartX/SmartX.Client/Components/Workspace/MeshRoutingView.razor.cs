using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;
using SmartX.Client.Models;
using SmartX.Client.Services;
using SmartX.Contracts;

namespace SmartX.Client.Components.Workspace;

public partial class MeshRoutingView
{
    [Inject] private GatewayApi Api { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;
    [Parameter] public bool Active { get; set; }
    [Parameter] public List<SensorDevice> Sensors { get; set; } = [];

    private MeshTopologySnapshot? Topology;
    private Dictionary<string, MeshNode> _nodesById = [];
    private TelemetryHistoryResult? History;
    private string SelectedSensorId = "";
    private string SimulatedOutageId = "";
    private string FromLocal = "";
    private string ToLocal = "";
    private int HistoryLimit = 50;
    private string Error = "";
    private bool Loading;
    private DateTimeOffset _lastRefresh;
    private ElementReference _graphSvg;
    private readonly Dictionary<string, (double X, double Y)> _manualPositions = [];
    private string? _dragNodeId;
    private long _dragPointerId;
    private double _dragStartClientX;
    private double _dragStartClientY;
    private (double X, double Y) _dragStartPosition;
    private double _svgWidth;
    private double _svgHeight;
    private bool _dragMoved;
    private int ActiveCount => Topology?.Nodes.Count(n => n.SensorId is not null && n.Status != "offline") ?? 0;
    private int DisconnectedCount => Topology?.Traversal.UnreachableNodeIds.Count(id =>
        _nodesById[id].Status != "offline") ?? 0;
    private int OfflineCount => Topology?.Nodes.Count(n => n.SensorId is not null && n.Status == "offline") ?? 0;
    private bool DenseGraph => VisibleNodes.Length > 13;

    protected override async Task OnParametersSetAsync()
    {
        if (Active && !Loading && DateTimeOffset.UtcNow - _lastRefresh > TimeSpan.FromSeconds(5))
            await RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        if (Loading) return;
        Loading = true;
        _lastRefresh = DateTimeOffset.UtcNow;
        try
        {
            if (string.IsNullOrWhiteSpace(SelectedSensorId)) SelectedSensorId = Sensors.FirstOrDefault()?.Id.ToString() ?? "";
            var query = new List<string>();
            if (!string.IsNullOrWhiteSpace(SelectedSensorId)) query.Add("target=" + Uri.EscapeDataString(SelectedSensorId));
            if (!string.IsNullOrWhiteSpace(SimulatedOutageId)) query.Add("offline=" + Uri.EscapeDataString(SimulatedOutageId));
            Topology = await Api.GetAsync<MeshTopologySnapshot>("api/mesh" + (query.Count == 0 ? "" : "?" + string.Join("&", query)));
            _nodesById = Topology.Nodes.ToDictionary(n => n.Id);
            if (Guid.TryParse(SelectedSensorId, out _))
                await LoadHistoryCoreAsync();
            Error = "";
        }
        catch (GatewayApiException exception) { Error = exception.Message; }
        catch (FormatException) { Error = "Enter valid start and end dates."; }
        finally { Loading = false; }
    }

    private async Task SelectionChangedAsync()
    {
        History = null;
        await RefreshAsync();
    }

    private Task OutageChangedAsync() => RefreshAsync();

    private async Task SelectNodeAsync(string id)
    {
        if (!Guid.TryParse(id, out Guid sensorId)) return;
        SelectedSensorId = sensorId.ToString();
        await SelectionChangedAsync();
    }

    private Task OnNodeKeyDownAsync(KeyboardEventArgs args, string id) =>
        args.Key is "Enter" or " " ? SelectNodeAsync(id) : Task.CompletedTask;

    private void BeginNodeDrag(PointerEventArgs args, string id)
    {
        if (args.Button != 0 || _dragNodeId is not null) return;
        _dragMoved = false;
        double[] size = ((IJSInProcessRuntime)JS).Invoke<double[]>("smartXMesh.capture", _graphSvg, args.PointerId);
        if (size.Length < 2 || size[0] <= 0 || size[1] <= 0) return;
        _dragNodeId = id;
        _dragPointerId = args.PointerId;
        _dragStartClientX = args.ClientX;
        _dragStartClientY = args.ClientY;
        _dragStartPosition = Position(id);
        _svgWidth = size[0];
        _svgHeight = size[1];
    }

    private void MoveNodeDrag(PointerEventArgs args)
    {
        if (_dragNodeId is null || args.PointerId != _dragPointerId) return;
        double dx = args.ClientX - _dragStartClientX;
        double dy = args.ClientY - _dragStartClientY;
        if (Math.Abs(dx) + Math.Abs(dy) < 3 && !_manualPositions.ContainsKey(_dragNodeId)) return;
        _dragMoved = true;
        double sideMargin = CaptionWidth(Node(_dragNodeId)) / 2 + 2;
        _manualPositions[_dragNodeId] = (
            Math.Round(Math.Clamp(_dragStartPosition.X + dx * 1100 / _svgWidth, sideMargin, 1100 - sideMargin), 1),
            Math.Round(Math.Clamp(_dragStartPosition.Y + dy * 780 / _svgHeight, 36, 680), 1));
    }

    private async Task EndNodeDragAsync(PointerEventArgs args)
    {
        if (_dragNodeId is null || args.PointerId != _dragPointerId) return;
        string id = _dragNodeId;
        bool moved = _dragMoved;
        _dragNodeId = null;
        await JS.InvokeVoidAsync("smartXMesh.release", _graphSvg, args.PointerId);
        if (!moved) await SelectNodeAsync(id);
    }

    private void ResetLayout() => _manualPositions.Clear();

    private async Task LoadHistoryAsync()
    {
        Loading = true;
        try { await LoadHistoryCoreAsync(); Error = ""; }
        catch (GatewayApiException exception) { Error = exception.Message; }
        catch (FormatException) { Error = "Enter valid start and end dates."; }
        finally { Loading = false; }
    }

    private async Task LoadHistoryCoreAsync()
    {
        if (!Guid.TryParse(SelectedSensorId, out Guid id)) return;
        var query = new List<string> { $"limit={HistoryLimit}" };
        if (!string.IsNullOrWhiteSpace(FromLocal)) query.Add("from=" + Uri.EscapeDataString(ParseLocal(FromLocal)));
        if (!string.IsNullOrWhiteSpace(ToLocal)) query.Add("to=" + Uri.EscapeDataString(ParseLocal(ToLocal)));
        History = await Api.GetAsync<TelemetryHistoryResult>($"api/mesh/history/{id}?{string.Join("&", query)}");
    }

    private static string ParseLocal(string value)
    {
        if (!DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out DateTime date))
            throw new FormatException();
        return new DateTimeOffset(date).ToString("O", CultureInfo.InvariantCulture);
    }

    private async Task ClearRangeAsync()
    {
        FromLocal = ToLocal = "";
        await LoadHistoryAsync();
    }

    private MeshNode[] VisibleNodes
    {
        get
        {
            if (Topology is null) return [];
            string[] route = Topology.Route.NodeIds.Length <= 40 ? Topology.Route.NodeIds
                : Topology.Route.NodeIds.Take(20).Concat(Topology.Route.NodeIds.TakeLast(20)).ToArray();
            var priority = route.ToHashSet();
            priority.Add(Topology.Route.TargetId);
            if (Topology.SimulatedOfflineSensorId is Guid failed) priority.Add(failed.ToString("N"));
            return Topology.Nodes.Where(n => n.Id == "gateway" || priority.Contains(n.Id))
                .Concat(Topology.Nodes.Where(n => n.Id != "gateway" && !priority.Contains(n.Id)))
                .DistinctBy(n => n.Id).Take(48).ToArray();
        }
    }

    private MeshLink[] VisibleLinks
    {
        get
        {
            if (Topology is null) return [];
            var ids = VisibleNodes.Select(n => n.Id).ToHashSet();
            return Topology.Links.Where(l => ids.Contains(l.From) && ids.Contains(l.To)).ToArray();
        }
    }

    private (double X, double Y) Position(string id)
    {
        if (_manualPositions.TryGetValue(id, out var manual)) return manual;
        if (id == "gateway") return (550, 345);
        MeshNode[] nodes = VisibleNodes.Where(n => n.Id != "gateway")
            .OrderBy(n => n.Name, StringComparer.OrdinalIgnoreCase).ThenBy(n => n.Id).ToArray();
        int index = Array.FindIndex(nodes, n => n.Id == id);
        if (index < 0) return (550, 345);
        int ringCount, inRing;
        double radius, offset = 0;
        if (nodes.Length <= 9)
        {
            radius = 270;
            ringCount = nodes.Length;
            inRing = index;
        }
        else if (nodes.Length <= 18)
        {
            int innerCount = (nodes.Length + 1) / 2;
            bool outer = index >= innerCount;
            radius = outer ? 340 : 190;
            ringCount = outer ? nodes.Length - innerCount : innerCount;
            inRing = outer ? index - innerCount : index;
            if (outer) offset = Math.PI / ringCount;
        }
        else
        {
            int ring = index / 16;
            radius = 150 + ring * 100;
            ringCount = Math.Min(16, nodes.Length - ring * 16);
            inRing = index % 16;
        }
        double angle = -Math.PI / 2 + offset + 2 * Math.PI * inRing / ringCount;
        return (Math.Round(550 + Math.Cos(angle) * radius, 1), Math.Round(345 + Math.Sin(angle) * radius, 1));
    }

    private string LinkClass(MeshLink link)
    {
        if (Topology is null) return "mesh-graph-link";
        string[] route = Topology.Route.NodeIds;
        for (int i = 1; i < route.Length; i++)
            if (SameEdge(link, route[i - 1], route[i])) return "mesh-graph-link is-route";
        return Topology.MinimumSpanningTree.Any(e => SameEdge(e, link.From, link.To))
            ? "mesh-graph-link is-tree" : "mesh-graph-link";
    }
    private int LinkLayer(MeshLink link)
    {
        string css = LinkClass(link);
        return css.Contains("is-route", StringComparison.Ordinal) ? 2
            : css.Contains("is-tree", StringComparison.Ordinal) ? 1 : 0;
    }
    private static bool SameEdge(MeshLink edge, string a, string b) =>
        edge.From == a && edge.To == b || edge.From == b && edge.To == a;

    private MeshNode Node(string id) => _nodesById[id];

    private static double CaptionWidth(MeshNode node) => Math.Max(152, Math.Round(24 + node.Name.Length * 7.2, 1));

    private string IconKind(MeshNode node)
    {
        if (node.SensorId is not Guid id) return "gateway";
        SensorDevice? sensor = Sensors.FirstOrDefault(s => s.Id == id);
        return sensor is null ? "sensor" : SensorIconClassifier.For(sensor);
    }
}
