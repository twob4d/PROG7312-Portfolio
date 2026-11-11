using SmartX.Contracts;
using SmartX.Domain;
using Xunit;

namespace SmartX.Tests;

public sealed class MeshRoutingTests
{
    private static readonly DateTimeOffset BaseTime = new(2026, 11, 11, 7, 0, 0, TimeSpan.Zero);

    [Fact]
    public void TimestampIndexKeepsEqualTimestampsAndEvictsOldestArrival()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid();
        var index = new TelemetryHistoryIndex(3);
        index.Add(Reading(a, BaseTime, 1));
        index.Add(Reading(a, BaseTime, 2));
        index.Add(Reading(b, BaseTime.AddSeconds(1), 3));
        var before = index.Query(a, BaseTime, BaseTime, 50);
        Assert.Equal(2, before.TotalMatches);
        Assert.Equal([2, 1], before.Readings.Select(r => r.IntValue!.Value));

        index.Add(Reading(a, BaseTime.AddSeconds(2), 4));
        var after = index.Query(a, null, null, 50);
        Assert.Equal(2, after.RetainedReadings);
        Assert.Equal([4, 2], after.Readings.Select(r => r.IntValue!.Value));
        Assert.Single(index.Query(b, null, null, 50).Readings);
    }

    [Fact]
    public void TimestampRangeQueryReturnsNewestMatchesWithCorrectCountAfterManyRotations()
    {
        Guid sensor = Guid.NewGuid();
        var index = new TelemetryHistoryIndex(1000);
        foreach (int i in Enumerable.Range(0, 600).Reverse())
            index.Add(Reading(sensor, BaseTime.AddSeconds(i), i));
        var result = index.Query(sensor, BaseTime.AddSeconds(100), BaseTime.AddSeconds(300), 10);
        Assert.Equal(201, result.TotalMatches);
        Assert.Equal(600, result.RetainedReadings);
        Assert.Equal(Enumerable.Range(291, 10).Reverse(), result.Readings.Select(r => r.IntValue!.Value));
    }

    [Fact]
    public void GraphFindsOptimalRouteAndSpanningTreeAcrossActiveNodes()
    {
        SensorDevice[] sensors = Sensors();
        MeshTopologySnapshot graph = MeshGraph.Build(sensors, sensors[^1].Id);
        Assert.True(graph.Route.Reachable);
        Assert.Equal(MeshGraph.GatewayId, graph.Route.NodeIds[0]);
        Assert.Equal(sensors[^1].Id.ToString("N"), graph.Route.NodeIds[^1]);
        Assert.Equal(graph.Nodes.Length - 1, graph.MinimumSpanningTree.Length);
        Assert.Equal(graph.MinimumSpanningTree.Sum(e => e.Cost), graph.TreeCost);
        int routeCost = graph.Route.NodeIds.Zip(graph.Route.NodeIds.Skip(1), (a, b) =>
            graph.Links.Single(e => e.From == a && e.To == b || e.From == b && e.To == a).Cost).Sum();
        Assert.Equal(routeCost, graph.Route.TotalCost);
        Assert.True(graph.TreeRoute.Reachable);
        Assert.True(graph.TreeRoute.TotalCost >= graph.Route.TotalCost);
        Assert.Equal(graph.Nodes.Length, graph.Traversal.BreadthFirstOrder.Length);
        Assert.Empty(graph.Traversal.UnreachableNodeIds);
        Assert.Equal(0, graph.Traversal.HopCountById[MeshGraph.GatewayId]);
        Assert.True(graph.Links.Length > graph.MinimumSpanningTree.Length);
    }

    [Fact]
    public void OfflineRelayIsRemovedAndRemainingSensorsReroute()
    {
        SensorDevice[] sensors = Sensors();
        string failed = sensors[1].Id.ToString("N");
        MeshTopologySnapshot healed = MeshGraph.Build(sensors.Select(s => s.Id == sensors[1].Id
            ? s with { Status = "offline", SignalStrength = 0 } : s), sensors[^1].Id);
        Assert.True(healed.Route.Reachable);
        Assert.DoesNotContain(failed, healed.Route.NodeIds);
        Assert.DoesNotContain(healed.Links, e => e.From == failed || e.To == failed);
        Assert.Equal(sensors.Length - 1, healed.MinimumSpanningTree.Length);
        Assert.False(MeshGraph.Build(sensors.Select(s => s.Id == sensors[^1].Id
            ? s with { Status = "offline" } : s), sensors[^1].Id).Route.Reachable);
    }

    [Fact]
    public void LargeMeshKeepsEveryActiveSensorConnected()
    {
        SensorDevice[] sensors = Enumerable.Range(0, 2500)
            .Select(i => Sensor($"Node {i}", $"{i:X12}", $"Hydroponics - Zone {i / 50:D3}", 75 + i % 25))
            .ToArray();
        MeshTopologySnapshot graph = MeshGraph.Build(sensors, sensors[^1].Id);
        Assert.Equal(2500, graph.MinimumSpanningTree.Length);
        Assert.Equal(2501, graph.Traversal.BreadthFirstOrder.Length);
        Assert.True(graph.Route.Reachable);
        Assert.Equal(sensors[^1].Id.ToString("N"), graph.Route.NodeIds[^1]);
    }

    [Fact]
    public void SimulatedOutageUsesExistingAlternateLinksWithoutChangingSourceDevices()
    {
        SensorDevice[] sensors = Sensors();
        string failed = sensors[0].Id.ToString("N");
        MeshTopologySnapshot before = MeshGraph.Build(sensors, sensors[2].Id);
        MeshTopologySnapshot after = MeshGraph.Build(sensors, sensors[2].Id, sensors[0].Id);
        Assert.Contains(failed, before.Route.NodeIds);
        Assert.True(after.Route.Reachable);
        Assert.DoesNotContain(failed, after.Route.NodeIds);
        Assert.Equal("online", sensors[0].Status);
        Assert.Equal("offline", after.Nodes.Single(n => n.Id == failed).Status);
        Assert.Contains(failed, after.Traversal.UnreachableNodeIds);
        Assert.DoesNotContain(after.Links, e => e.From == failed || e.To == failed);
    }

    [Fact]
    public void BreadthFirstSearchSeparatesOfflineFromDisconnectedSensors()
    {
        SensorDevice[] sensors = Sensors();
        SensorDevice[] impaired = sensors.Select(s => s.Id == sensors[0].Id || s.Id == sensors[1].Id
            ? s with { Status = "offline", SignalStrength = 0 } : s).ToArray();
        MeshTopologySnapshot graph = MeshGraph.Build(impaired, sensors[2].Id);
        Assert.False(graph.Route.Reachable);
        Assert.False(graph.TreeRoute.Reachable);
        Assert.Contains(sensors[2].Id.ToString("N"), graph.Traversal.UnreachableNodeIds);
        Assert.Equal("online", graph.Nodes.Single(n => n.SensorId == sensors[2].Id).Status);
        Assert.Equal(3, graph.Traversal.UnreachableNodeIds.Length);
        Assert.Equal(graph.Traversal.BreadthFirstOrder.Length + graph.Traversal.UnreachableNodeIds.Length,
            graph.Nodes.Length);
    }

    private static DeviceTelemetry Reading(Guid id, DateTimeOffset time, int value) =>
        new(id, "power", time, null, value, null);

    private static SensorDevice[] Sensors() =>
    [
        Sensor("A", "AA:00", "Hydroponics - 1", 90),
        Sensor("B", "AA:01", "Hydroponics - 2", 80),
        Sensor("C", "AA:02", "Hydroponics - 3", 70),
        Sensor("D", "BB:00", "Storage - 1", 88),
        Sensor("E", "BB:01", "Storage - 2", 85),
        Sensor("F", "CC:00", "Utilities - 1", 92)
    ];

    private static SensorDevice Sensor(string name, string mac, string location, int signal) =>
        new(Guid.NewGuid(), name, mac, location, "Environment", "online", signal, BaseTime);
}
