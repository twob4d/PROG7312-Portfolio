namespace SmartX.Contracts;

public sealed record MeshNode(string Id, Guid? SensorId, string Name, string MacAddress,
    string Location, string Status, int SignalStrength);

public sealed record MeshLink(string From, string To, int Cost, string Kind);

public sealed record MeshRoute(string TargetId, bool Reachable, int TotalCost, string[] NodeIds);

public sealed record MeshTraversal(string[] BreadthFirstOrder, string[] UnreachableNodeIds,
    Dictionary<string, int> HopCountById);

public sealed record MeshTopologySnapshot(MeshNode[] Nodes, MeshLink[] Links,
    MeshLink[] MinimumSpanningTree, int TreeCost, MeshRoute Route, MeshRoute TreeRoute,
    MeshTraversal Traversal, Guid? SimulatedOfflineSensorId, DateTimeOffset GeneratedAt);
