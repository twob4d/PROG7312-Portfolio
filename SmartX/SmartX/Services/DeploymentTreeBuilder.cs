using SmartX.Contracts;

namespace SmartX.Services;

public sealed class DeploymentTreeBuilder
{
    public DeploymentNode Build(IEnumerable<SensorDevice> sensors)
    {
        var root = new Branch(DeploymentLocation.FacilityName, "facility");
        foreach (var sensor in sensors)
        {
            string[] segments = DeploymentLocation.Parse(sensor.Location);
            Branch parent = root;
            for (int index = 0; index < segments.Length; index++)
                parent = parent.GetLocation(segments[index], index == 0 ? "zone" : "sub-zone");
            if (parent.Children.ContainsKey(sensor.Name))
                throw new ArgumentException($"'{sensor.Name}' already names a device or sub-zone at '{sensor.Location}'. Use a different device name or location.");
            var device = new Branch(sensor.Name, "device") { SensorId = sensor.Id };
            device.Children.Add("reading", new Branch(ReadingName(sensor), "sensor"));
            parent.Children.Add(sensor.Name, device);
        }
        return root.Freeze();
    }

    private static string ReadingName(SensorDevice sensor) => sensor.Category switch
    {
        "Power" => "Power Reading",
        "Actuator" => $"{(sensor.ControlMetric ?? "valve")} State",
        "Security" => "Motion State",
        _ => sensor.Location.Contains("Storage", StringComparison.OrdinalIgnoreCase) ? "Temperature Probe" : "Moisture Probe"
    };

    private sealed class Branch(string name, string type)
    {
        public Guid? SensorId { get; init; }
        public string Type { get; } = type;
        public Dictionary<string, Branch> Children { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Branch GetLocation(string childName, string childType)
        {
            if (Children.TryGetValue(childName, out var child))
            {
                if (child.Type != childType)
                    throw new ArgumentException($"'{childName}' is already a device. A location cannot be placed inside a device.");
                return child;
            }
            var location = new Branch(childName, childType);
            Children.Add(childName, location);
            return location;
        }
        public DeploymentNode Freeze() => new(name, Type,
            Children.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase).Select(pair => pair.Value.Freeze()).ToArray()) { SensorId = SensorId };
    }
}
