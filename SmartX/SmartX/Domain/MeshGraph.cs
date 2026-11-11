using SmartX.Contracts;

namespace SmartX.Domain;

/// <summary>Deterministic topology model. Links are estimates derived from location and signal, not radio measurements.</summary>
public static class MeshGraph
{
    public const string GatewayId = "gateway";

    public static MeshTopologySnapshot Build(IEnumerable<SensorDevice> devices, Guid? target = null,
        Guid? simulatedOutage = null)
    {
        SensorDevice[] sensors = devices.OrderBy(s => s.MacAddress, StringComparer.OrdinalIgnoreCase)
            .Select(s => s.Id == simulatedOutage ? s with { Status = "offline", SignalStrength = 0 } : s).ToArray();
        if (target is Guid id && !sensors.Any(s => s.Id == id))
            throw new ArgumentException("The selected sensor is not registered.", nameof(target));
        if (simulatedOutage is Guid outage && !sensors.Any(s => s.Id == outage))
            throw new ArgumentException("The outage sensor is not registered.", nameof(simulatedOutage));

        var nodes = new[] { new MeshNode(GatewayId, null, "SXM gateway", "", "Core", "online", 100) }
            .Concat(sensors.Select(s => new MeshNode(s.Id.ToString("N"), s.Id, s.Name,
                s.MacAddress, s.Location, s.Status, s.SignalStrength))).ToArray();
        // Candidate radio adjacencies remain fixed when a node fails. Only its incident links disappear.
        SensorDevice[][] groups = sensors
            .GroupBy(s => DeploymentLocation.Parse(s.Location)[0])
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderBy(s => s.Location, StringComparer.OrdinalIgnoreCase)
                .ThenBy(s => s.MacAddress, StringComparer.OrdinalIgnoreCase).ToArray()).ToArray();
        var links = new List<MeshLink>();
        var seen = new HashSet<(string, string)>();
        void Connect(SensorDevice first, SensorDevice second, string kind, int distance)
        {
            string a = first.Id.ToString("N"), b = second.Id.ToString("N");
            var pair = string.CompareOrdinal(a, b) < 0 ? (a, b) : (b, a);
            if (seen.Add(pair)) links.Add(new MeshLink(pair.Item1, pair.Item2,
                10 + distance * 2 + (200 - first.SignalStrength - second.SignalStrength) / 8, kind));
        }
        void Gateway(SensorDevice sensor)
        {
            string id = sensor.Id.ToString("N");
            if (seen.Add((GatewayId, id)))
                links.Add(new MeshLink(GatewayId, id, 15 + (100 - sensor.SignalStrength) / 4, "gateway"));
        }

        for (int groupIndex = 0; groupIndex < groups.Length; groupIndex++)
        {
            SensorDevice[] group = groups[groupIndex];
            for (int i = 0; i < group.Length; i++)
                for (int jump = 1; jump <= 2 && i + jump < group.Length; jump++)
                    Connect(group[i], group[i + jump], "local", jump);
            if (groupIndex == 0 || groupIndex == 1) Gateway(group[0]);
            if (groupIndex == 0 && group.Length > 1) Gateway(group[1]);
            if (groupIndex > 0)
            {
                Connect(groups[groupIndex - 1][0], group[0], "relay", 3);
                if (groups[groupIndex - 1].Length > 1) Connect(groups[groupIndex - 1][1], group[0], "relay", 4);
            }
            if (groupIndex > 1) Connect(groups[groupIndex - 2][0], group[0], "relay", 5);
        }
        if (groups.Length > 2) Connect(groups[^1][0], groups[0][0], "relay", 5);

        string targetId = target?.ToString("N") ?? sensors.FirstOrDefault()?.Id.ToString("N") ?? GatewayId;
        var active = nodes.Where(n => n.Status != "offline").Select(n => n.Id).ToHashSet();
        MeshLink[] edges = links.Where(l => active.Contains(l.From) && active.Contains(l.To)).ToArray();
        var (tree, treeCost) = Kruskal(nodes, edges);
        return new MeshTopologySnapshot(nodes, edges, tree, treeCost,
            ShortestRoute(nodes, edges, targetId), ShortestRoute(nodes, tree, targetId),
            Traverse(nodes, edges), simulatedOutage, DateTimeOffset.UtcNow);
    }

    private static MeshTraversal Traverse(MeshNode[] nodes, MeshLink[] links)
    {
        var adjacency = nodes.ToDictionary(n => n.Id, _ => new List<string>());
        foreach (MeshLink edge in links)
        {
            adjacency[edge.From].Add(edge.To);
            adjacency[edge.To].Add(edge.From);
        }
        foreach (List<string> neighbors in adjacency.Values) neighbors.Sort(StringComparer.Ordinal);
        var hops = new Dictionary<string, int> { [GatewayId] = 0 };
        var order = new List<string>();
        var queue = new Queue<string>();
        queue.Enqueue(GatewayId);
        while (queue.TryDequeue(out string? current))
        {
            order.Add(current);
            foreach (string neighbor in adjacency[current])
            {
                if (hops.ContainsKey(neighbor)) continue;
                hops[neighbor] = hops[current] + 1;
                queue.Enqueue(neighbor);
            }
        }
        return new MeshTraversal(order.ToArray(),
            nodes.Where(n => !hops.ContainsKey(n.Id)).Select(n => n.Id).ToArray(), hops);
    }

    private static (MeshLink[] Links, int Cost) Kruskal(MeshNode[] nodes, MeshLink[] links)
    {
        var parent = nodes.ToDictionary(n => n.Id, n => n.Id);
        var rank = nodes.ToDictionary(n => n.Id, _ => 0);
        string Find(string id)
        {
            if (parent[id] != id) parent[id] = Find(parent[id]);
            return parent[id];
        }
        var chosen = new List<MeshLink>();
        int cost = 0;
        foreach (MeshLink edge in links.OrderBy(e => e.Cost).ThenBy(e => e.From, StringComparer.Ordinal).ThenBy(e => e.To, StringComparer.Ordinal))
        {
            string a = Find(edge.From), b = Find(edge.To);
            if (a == b) continue;
            if (rank[a] < rank[b]) (a, b) = (b, a);
            parent[b] = a;
            if (rank[a] == rank[b]) rank[a]++;
            chosen.Add(edge);
            cost += edge.Cost;
        }
        return (chosen.ToArray(), cost);
    }

    private static MeshRoute ShortestRoute(MeshNode[] nodes, MeshLink[] links, string target)
    {
        var adjacency = nodes.ToDictionary(n => n.Id, _ => new List<(string Id, int Cost)>());
        foreach (MeshLink edge in links)
        {
            adjacency[edge.From].Add((edge.To, edge.Cost));
            adjacency[edge.To].Add((edge.From, edge.Cost));
        }
        var distance = new Dictionary<string, int> { [GatewayId] = 0 };
        var previous = new Dictionary<string, string>();
        var queue = new PriorityQueue<string, int>();
        queue.Enqueue(GatewayId, 0);
        while (queue.TryDequeue(out string? current, out int cost))
        {
            if (cost != distance[current]) continue;
            if (current == target) break;
            foreach (var neighbor in adjacency[current])
            {
                int candidate = cost + neighbor.Cost;
                if (candidate >= distance.GetValueOrDefault(neighbor.Id, int.MaxValue)) continue;
                distance[neighbor.Id] = candidate;
                previous[neighbor.Id] = current;
                queue.Enqueue(neighbor.Id, candidate);
            }
        }
        if (!distance.TryGetValue(target, out int total)) return new MeshRoute(target, false, 0, []);
        var path = new List<string> { target };
        while (path[^1] != GatewayId) path.Add(previous[path[^1]]);
        path.Reverse();
        return new MeshRoute(target, true, total, path.ToArray());
    }
}
