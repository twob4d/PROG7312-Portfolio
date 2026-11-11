using SmartX.Contracts;

namespace SmartX.Services;

public sealed class DeploymentValidator
{
    public const int MaximumDepth = 64;
    public const int MaximumNodes = 10_000;
    private static readonly Dictionary<string, string[]> Children = new()
    {
        ["facility"] = ["zone"], ["zone"] = ["sub-zone", "device"],
        ["sub-zone"] = ["sub-zone", "device"], ["device"] = ["sensor"], ["sensor"] = []
    };

    public DeploymentValidation Validate(DeploymentNode root)
    {
        var trace = new List<DeploymentTraceStep>();
        var visited = new HashSet<DeploymentNode>(ReferenceEqualityComparer.Instance);
        int maxDepth = 0, unsafeRoutes = 0;
        void Walk(DeploymentNode? node, string? parentType, int depth, string path)
        {
            if (trace.Count >= MaximumNodes) { unsafeRoutes++; return; }
            string? error = node is null ? "Missing node."
                : depth > MaximumDepth ? "Depth safety limit exceeded; branch stopped."
                : !visited.Add(node) ? "Cycle or shared child detected; branch stopped."
                : string.IsNullOrWhiteSpace(node.Name) || node.Name.Length > 120 ? "Name must be 1–120 characters."
                : node.Type is null || !Children.ContainsKey(node.Type) ? "Unknown deployment type."
                : parentType is null && node.Type != "facility" ? "Root must be a facility."
                : parentType is not null && (!Children.TryGetValue(parentType, out var allowed) || !allowed.Contains(node.Type)) ? "Invalid parent/child deployment relationship."
                : node.Children is null ? "Children collection is required."
                : node.Type == "sensor" && node.Children.Length != 0 ? "Sensors must be leaves."
                : null;
            maxDepth = Math.Max(maxDepth, depth);
            trace.Add(new(node?.Name ?? "(missing)", node?.Type ?? "unknown", depth, path, error is null,
                error ?? (node!.Children!.Length == 0 ? "Leaf base case reached; valid route." : "Hierarchy relationship verified.")));
            if (error is not null) { unsafeRoutes++; return; }
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var child in node!.Children!)
            {
                if (trace.Count >= MaximumNodes) { unsafeRoutes++; break; }
                if (child is not null && !names.Add(child.Name)) unsafeRoutes++;
                Walk(child, node.Type, depth + 1, path + " → " + child?.Name);
            }
        }
        Walk(root, null, 0, root?.Name ?? "(missing)");
        return new(unsafeRoutes == 0, unsafeRoutes == 0
            ? "Topology validated. Every node has a safe route to the gateway."
            : $"Validation found {unsafeRoutes} unsafe deployment route(s).",
            trace.Count, maxDepth, unsafeRoutes, trace, DateTimeOffset.UtcNow);
    }
}
