using SmartX.Contracts;

namespace SmartX.Services;

public sealed class MeshConnectionSimulation(Random? random = null)
{
    private readonly Random _random = random ?? Random.Shared;
    private readonly Dictionary<Guid, SensorDevice> _states = [];
    private readonly List<DeviceConnectionEvent> _events = [];
    private DateTimeOffset? _nextFault;
    private DateTimeOffset? _recoverAt;
    private Guid? _faultDevice;
    private long _sequence;

    public SensorDevice[] GetSensors(IEnumerable<SensorDevice> registered)
    {
        SensorDevice[] sensors = registered.ToArray();
        var ids = sensors.Select(sensor => sensor.Id).ToHashSet();
        foreach (Guid removed in _states.Keys.Where(id => !ids.Contains(id)).ToArray())
            _states.Remove(removed);
        foreach (SensorDevice sensor in sensors)
        {
            _states[sensor.Id] = _states.TryGetValue(sensor.Id, out var state)
                ? sensor with { Status = state.Status, SignalStrength = state.SignalStrength, LastSeen = state.LastSeen }
                : sensor with { Status = "online", SignalStrength = Math.Clamp(sensor.SignalStrength, 75, 99) };
        }
        return sensors.Select(sensor => _states[sensor.Id]).ToArray();
    }

    public DeviceConnectionEvent[] GetEvents() => _events.ToArray();
    public bool IsOffline(Guid id) => _states.TryGetValue(id, out var sensor) && sensor.Status == "offline";

    public void Advance(DateTimeOffset now)
    {
        _nextFault ??= now.AddSeconds(_random.Next(5, 11) * 8);
        if (_faultDevice is Guid previous && _recoverAt <= now)
        {
            Change(previous, "online", _random.Next(78, 100), now);
            _faultDevice = null;
            _recoverAt = null;
        }
        if (_faultDevice is not null || now < _nextFault || _states.Count == 0) return;
        Guid id = _states.Keys.ElementAt(_random.Next(_states.Count));
        bool offline = _random.Next(2) == 0;
        Change(id, offline ? "offline" : "warning", offline ? 0 : _random.Next(25, 60), now);
        _faultDevice = id;
        _recoverAt = now.AddSeconds(16);
        _nextFault = now.AddSeconds(_random.Next(5, 11) * 8);
    }

    public void RecordReading(Guid id, DateTimeOffset now, bool submitted = false)
    {
        if (submitted && _states[id].Status != "online")
        {
            Change(id, "online", _random.Next(78, 100), now);
            if (_faultDevice == id) { _faultDevice = null; _recoverAt = null; }
        }
        _states[id] = _states[id] with { LastSeen = now };
    }

    private void Change(Guid id, string status, int strength, DateTimeOffset now)
    {
        if (!_states.TryGetValue(id, out var sensor)) return;
        _states[id] = sensor with { Status = status, SignalStrength = strength };
        string level = status == "offline" ? "critical" : status == "warning" ? "warning" : "healthy";
        string message = status == "offline" ? "Device offline - gateway packets paused."
            : status == "warning" ? $"Weak signal detected - {strength}% strength."
            : "Signal recovered - device back online.";
        _events.Insert(0, new(++_sequence, id, sensor.Name, level, message, now, strength));
        if (_events.Count > 128) _events.RemoveAt(_events.Count - 1);
    }
}
