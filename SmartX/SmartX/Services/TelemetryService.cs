using SmartX.Contracts;
using SmartX.Domain;
using System.Collections.Concurrent;

namespace SmartX.Services;

public sealed class TelemetryService
{
    private readonly object _sync = new();
    private readonly SensorRegistry _registry;
    private readonly Dictionary<Guid, DeviceTelemetry> _latest = [];
    private readonly Dictionary<Guid, DateTimeOffset> _externalUntil = [];
    private readonly ConcurrentDictionary<Guid, bool> _actuatorStates = new();
    private readonly MeshConnectionSimulation _connections;
    private readonly HashSet<Guid> _contributing = [];
    private readonly TelemetryRingBuffer<DeviceTelemetry> _packets = new(16_384);
    private readonly TelemetryHistoryIndex _sensorHistory = new(16_384);
    private readonly TelemetryRingBuffer<TelemetryPoint> _history = new(288);
    private readonly PacketRateCounter _arrivals = new();
    private double _moistureSum;
    private int _moistureCount;
    private PowerMeter _powerTotal = new(0);
    private readonly JaggedBatchSnapshot _batches;
    private readonly JaggedBatchSnapshot _batchPreview;
    private readonly TelemetryService? _guest;
    public long AcceptedPackets { get; private set; }
    public event Action<DeviceTelemetry>? PacketAccepted;

    public TelemetryService(SensorRegistry registry, IssueService issues, MeshConnectionSimulation? connections = null)
        : this(registry, true, connections) { }

    private TelemetryService(SensorRegistry registry, bool createGuest, MeshConnectionSimulation? connections = null)
    {
        _registry = registry;
        _connections = connections ?? new MeshConnectionSimulation();
        var random = new Random(10437348);
        float[][] raw = Enumerable.Range(0, 24).Select(hour =>
            Enumerable.Range(0, 384 + hour * 11).Select(_ => 20f + (float)random.NextDouble() * 10).ToArray()).ToArray();
        var flattened = TelemetryBatchProcessor.Flatten(raw, "temperature");
        _batches = new(raw.Length, raw.Select(row => row.Length).ToArray(), flattened.Count, flattened, DateTimeOffset.UtcNow);
        _batchPreview = _batches with
        {
            Packets = TelemetryBatchProcessor.Flatten(raw.Select(row => row.Take(8).ToArray()).ToArray(), "temperature"),
            IsPreview = true
        };
        for (int i = 287; i >= 0; i--) SimulateCore(DateTimeOffset.UtcNow.AddSeconds(-i * 5), false);
        if (createGuest) _guest = new TelemetryService(new SensorRegistry(), false);
    }

    public DeviceTelemetry Ingest(TelemetryReadingRequest request)
    {
        string? error = TelemetryRequestValidator.Validate(request, _registry.Find(request.SensorId));
        if (error is not null) throw new ArgumentException(error);
        lock (_sync)
        {
            DateTimeOffset now = DateTimeOffset.UtcNow;
            _connections.GetSensors(_registry.GetSensors());
            _connections.RecordReading(request.SensorId, now, submitted: true);
            SynchroniseTotals();
            var reading = Accept(request, now);
            _externalUntil[request.SensorId] = now.AddMinutes(5);
            _history.Add(Aggregate(now));
            return reading;
        }
    }

    public void SetActuatorState(Guid deviceId, bool enabled) => _actuatorStates[deviceId] = enabled;

    private DeviceTelemetry Accept(TelemetryReadingRequest request, DateTimeOffset now)
    {
        var reading = new DeviceTelemetry(request.SensorId, request.Metric, now,
            request.FloatValue, request.IntValue, request.BoolValue);
        if (_latest.TryGetValue(request.SensorId, out var previous) && _contributing.Remove(request.SensorId))
            UpdateTotals(previous, -1);
        _latest[request.SensorId] = reading;
        if (!_connections.IsOffline(request.SensorId))
        {
            UpdateTotals(reading, 1);
            _contributing.Add(request.SensorId);
        }
        _connections.RecordReading(request.SensorId, now);
        _packets.Add(reading);
        _sensorHistory.Add(reading);
        PacketAccepted?.Invoke(reading);
        _arrivals.Add(now);
        AcceptedPackets++;
        return reading;
    }

    public void Simulate(DateTimeOffset now)
    {
        SimulateCore(now, true);
        _guest?.Simulate(now);
    }

    private void SimulateCore(DateTimeOffset now, bool simulateConnections)
    {
        lock (_sync)
        {
            SensorDevice[] devices = _connections.GetSensors(_registry.GetSensors());
            if (simulateConnections) _connections.Advance(now);
            SynchroniseTotals();
            foreach (var sensor in devices)
            {
                if (_connections.IsOffline(sensor.Id)) continue;
                if (_externalUntil.GetValueOrDefault(sensor.Id) > now) continue;
                var request = sensor.Category switch
                {
                    "Power" => new TelemetryReadingRequest(sensor.Id, "power", IntValue: Random.Shared.Next(290, 450)),
                    "Actuator" => new TelemetryReadingRequest(sensor.Id, sensor.ControlMetric ?? "valve",
                        BoolValue: _actuatorStates.GetValueOrDefault(sensor.Id)),
                    "Security" => new TelemetryReadingRequest(sensor.Id, "motion", BoolValue: Random.Shared.Next(2) == 1),
                    _ => sensor.Location.Contains("Storage")
                        ? new TelemetryReadingRequest(sensor.Id, "temperature", FloatValue: 3 + Random.Shared.NextSingle() * 5)
                        : new TelemetryReadingRequest(sensor.Id, "moisture", FloatValue: 60 + Random.Shared.NextSingle() * 18)
                };
                Accept(request, now);
            }
            _history.Add(Aggregate(now));
        }
    }

    private void SynchroniseTotals()
    {
        foreach (var (id, reading) in _latest)
        {
            if (_connections.IsOffline(id))
            {
                if (_contributing.Remove(id)) UpdateTotals(reading, -1);
            }
            else if (_contributing.Add(id)) UpdateTotals(reading, 1);
        }
    }

    public SensorDevice[] GetSensors(bool demo = false)
    {
        if (demo && _guest is not null) return _guest.GetSensors();
        lock (_sync) return _connections.GetSensors(_registry.GetSensors());
    }

    private void UpdateTotals(DeviceTelemetry reading, int direction)
    {
        if (reading.Metric == "moisture") { _moistureSum += direction * reading.FloatValue!.Value; _moistureCount += direction; }
        if (reading.Metric == "power") _powerTotal += new PowerMeter(direction * reading.IntValue!.Value);
    }

    private TelemetryPoint Aggregate(DateTimeOffset now) => new(now,
        _moistureCount == 0 ? 0 : _moistureSum / _moistureCount, _powerTotal.Watts, _arrivals.Count(now));

    public DashboardSnapshot CreateSnapshot(bool demo)
    {
        if (demo && _guest is not null) return _guest.CreateSnapshot(false);
        lock (_sync)
        {
            SensorDevice[] sensors = _connections.GetSensors(_registry.GetSensors());
            var ids = sensors.Select(s => s.Id).ToHashSet();
            DeviceTelemetry[] readings = _latest.Values.Where(r => ids.Contains(r.SensorId)).ToArray();
            TelemetryPoint[] history = _history.ToArray();
            var current = history[^1];
            var displays = new List<TypedPacketDisplay>();
            foreach (var r in readings)
            {
                if (r.FloatValue is float f) { var p = new TelemetryPacket<float>(r.Metric, f, r.Timestamp); displays.Add(new("float", p.Metric, p.Value.ToString("0.0"), p.Timestamp)); }
                else if (r.IntValue is int i) { var p = new TelemetryPacket<int>(r.Metric, i, r.Timestamp); displays.Add(new("int", p.Metric, p.Value.ToString(), p.Timestamp)); }
                else if (r.BoolValue is bool b) { var p = new TelemetryPacket<bool>(r.Metric, b, r.Timestamp); displays.Add(new("bool", p.Metric, p.Value.ToString(), p.Timestamp)); }
            }
            return new(new(sensors.Count(s => s.Status != "offline"), _arrivals.Count(DateTimeOffset.UtcNow),
                sensors.Count(s => s.Status != "online"), sensors.Length == 0 ? 0 : sensors.Average(s => s.SignalStrength)),
                current, history.TakeLast(60).ToArray(), displays, _batchPreview, current.Power,
                new PowerMeter(current.Power) > new PowerMeter(700), [])
                { DeviceReadings = readings, AcceptedPackets = AcceptedPackets,
                    Devices = sensors, ConnectionEvents = _connections.GetEvents() };
        }
    }

    public DeviceTelemetry[] GetRecentPackets() { lock (_sync) return _packets.ToArray(); }
    public TelemetryHistoryResult GetSensorHistory(Guid sensorId, DateTimeOffset? from, DateTimeOffset? to,
        int limit, bool demo = false)
    {
        if (demo && _guest is not null) return _guest.GetSensorHistory(sensorId, from, to, limit);
        return _sensorHistory.Query(sensorId, from, to, limit);
    }
    public JaggedBatchSnapshot GetJaggedBatchSnapshot() => _batches;
}
