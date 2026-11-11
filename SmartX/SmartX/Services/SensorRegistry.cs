using SmartX.Contracts;
using System.Text.Json;

namespace SmartX.Services;

public sealed class SensorRegistry
{
    private readonly object _sync = new();
    private readonly List<SensorDevice> _sensors = CreateSeededSensors();
    private readonly string? _storageFile;
    private readonly Dictionary<Guid, SensorDevice> _byId = [];
    private readonly HashSet<string> _macs = new(StringComparer.OrdinalIgnoreCase);
    private readonly DeploymentTreeBuilder _treeBuilder;
    private readonly DeploymentValidator _validator;

    public SensorRegistry(IConfiguration? configuration = null, DeploymentTreeBuilder? treeBuilder = null, DeploymentValidator? validator = null)
    {
        _treeBuilder = treeBuilder ?? new DeploymentTreeBuilder();
        _validator = validator ?? new DeploymentValidator();
        if (configuration is not null)
        {
            string directory = Path.GetFullPath(configuration["Storage:Path"] ?? "App_Data");
            Directory.CreateDirectory(directory);
            _storageFile = Path.Combine(directory, "sensors.json");
            if (File.Exists(_storageFile))
            {
                _sensors = JsonSerializer.Deserialize<List<SensorDevice>>(File.ReadAllText(_storageFile))
                    ?? throw new InvalidDataException("Sensor registry could not be read.");
                bool normalizedLocations = false;
                _sensors = _sensors.Select(sensor =>
                {
                    string location = DeploymentLocation.Normalize(sensor.Location);
                    normalizedLocations |= location != sensor.Location;
                    return sensor with { Location = location };
                }).ToList();
                bool added = false;
                foreach (SensorDevice seed in CreateSeededSensors().Where(s => s.ControlMetric is "pump" or "relay"))
                {
                    if (_sensors.Any(s => s.Id == seed.Id || s.MacAddress.Equals(seed.MacAddress, StringComparison.OrdinalIgnoreCase) ||
                        s.Name.Equals(seed.Name, StringComparison.OrdinalIgnoreCase) && s.Location.Equals(seed.Location, StringComparison.OrdinalIgnoreCase))) continue;
                    _sensors.Add(seed);
                    added = true;
                }
                if (added || normalizedLocations)
                {
                    if (normalizedLocations)
                    {
                        string backup = _storageFile + ".before-hyphen-locations.json";
                        if (!File.Exists(backup)) File.Copy(_storageFile, backup);
                    }
                    string temporary = _storageFile + ".tmp";
                    File.WriteAllText(temporary, JsonSerializer.Serialize(_sensors));
                    File.Move(temporary, _storageFile, overwrite: true);
                }
            }
        }
        foreach (var sensor in _sensors) { _byId.Add(sensor.Id, sensor); _macs.Add(sensor.MacAddress); }
    }

    public SensorDevice[] GetSensors(bool demo = false)
    {
        if (demo) return CreateSeededSensors().ToArray();
        lock (_sync) return _sensors.ToArray();
    }

    public SensorDevice? Find(Guid id)
    {
        lock (_sync) return _byId.GetValueOrDefault(id);
    }

    public SensorDevice Register(CreateSensorRequest request)
    {
        string? error = SensorRegistrationRules.Validate(request);
        if (error is not null) throw new ArgumentException(error);
        var sensor = new SensorDevice(Guid.NewGuid(), request.Name.Trim(),
            request.MacAddress.Trim().ToUpperInvariant(), DeploymentLocation.Normalize(request.Location), request.Category,
            "online", Random.Shared.Next(72, 99), DateTimeOffset.UtcNow);
        lock (_sync)
        {
            if (_macs.Contains(sensor.MacAddress))
                throw new DuplicateSensorException();
            if (_sensors.Count >= 10_000) throw new ArgumentException("Gateway capacity of 10,000 sensors reached.");

            DeploymentValidation placement = _validator.Validate(_treeBuilder.Build(_sensors.Append(sensor)));
            if (!placement.Valid) throw new ArgumentException("The device would create an invalid deployment: " + placement.Message);
            if (_storageFile is not null)
            {
                string temporary = _storageFile + ".tmp";
                File.WriteAllText(temporary, JsonSerializer.Serialize(new[] { sensor }.Concat(_sensors)));
                File.Move(temporary, _storageFile, overwrite: true);
            }
            _sensors.Insert(0, sensor);
            _byId.Add(sensor.Id, sensor);
            _macs.Add(sensor.MacAddress);
        }
        return sensor;
    }

    private static List<SensorDevice> CreateSeededSensors()
    {
        return
        [
            new(Guid.Parse("00000000-0000-0000-0000-000000000001"), "Reservoir Alpha", "8A:4F:2C:91:07:DE", "Hydroponics - Zone 01", "Environment", "online", 94, DateTimeOffset.UtcNow.AddSeconds(-8)),
            new(Guid.Parse("00000000-0000-0000-0000-000000000002"), "Solar Array West", "B2:91:6D:44:AE:10", "Rooftop - Node 04", "Power", "online", 87, DateTimeOffset.UtcNow.AddSeconds(-16)),
            new(Guid.Parse("00000000-0000-0000-0000-000000000003"), "Valve Controller", "0C:77:3A:9F:2B:E8", "Hydroponics - Zone 02", "Actuator", "warning", 61, DateTimeOffset.UtcNow.AddMinutes(-2)),
            new(Guid.Parse("00000000-0000-0000-0000-000000000004"), "Cold Room Sensor", "D4:30:15:8C:76:A1", "Storage - Node 02", "Environment", "online", 79, DateTimeOffset.UtcNow.AddSeconds(-29)),
            new(Guid.Parse("00000000-0000-0000-0000-000000000005"), "Main Inverter", "3E:C1:88:04:5A:9B", "Utilities - Node 01", "Power", "online", 92, DateTimeOffset.UtcNow.AddSeconds(-4)),
            new(Guid.Parse("00000000-0000-0000-0000-000000000006"), "Pump A", "AE:61:0B:88:3F:20", "Hydroponics - Zone 01", "Actuator", "online", 90, DateTimeOffset.UtcNow.AddSeconds(-6), "pump"),
            new(Guid.Parse("00000000-0000-0000-0000-000000000007"), "Smart Relay", "F0:2D:8C:54:19:A7", "Utilities - Node 02", "Actuator", "online", 88, DateTimeOffset.UtcNow.AddSeconds(-9), "relay")
        ];
    }
}
