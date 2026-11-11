using SmartX.Client.Models;
using SmartX.Contracts;

namespace SmartX.Client.Services;

public sealed class RadarSimulation
{
    private List<SensorDevice> _sources = [];
    private readonly Dictionary<Guid, SensorDevice> _readings = [];
    private readonly Dictionary<Guid, List<DeviceConnectionEvent>> _pending = [];
    private bool _started;
    private double _angle;
    private long _lastQueuedSequence;
    private bool _receivedSnapshot;
    public double Rotation { get; private set; }
    public List<RadarDetection> History { get; } = [];
    public int ActiveFaultCount => _sources.Count(sensor => sensor.Status is "warning" or "offline");

    public SensorDevice Reading(SensorDevice device) => _readings.GetValueOrDefault(device.Id, device);

    public void SetSensors(List<SensorDevice> sensors, IEnumerable<DeviceConnectionEvent> events)
    {
        _sources = sensors.ToList();
        var ids = sensors.Select(sensor => sensor.Id).ToHashSet();
        foreach (Guid removed in _readings.Keys.Where(id => !ids.Contains(id)).ToArray())
        { _readings.Remove(removed); _pending.Remove(removed); }
        foreach (SensorDevice sensor in sensors)
            _readings.TryAdd(sensor.Id, sensor);
        DeviceConnectionEvent[] incoming = events.OrderBy(item => item.Sequence).ToArray();
        if (!_receivedSnapshot)
        {
            foreach (var item in incoming.TakeLast(8)) AddHistory(ToDetection(item));
            _lastQueuedSequence = incoming.LastOrDefault()?.Sequence ?? 0;
            foreach (var item in incoming.GroupBy(item => item.DeviceId).Select(group => group.Last()))
                if (sensors.Any(sensor => sensor.Id == item.DeviceId && sensor.Status != "online")) Queue(item);
            _receivedSnapshot = true;
            return;
        }
        if (incoming.Length == 0 && _lastQueuedSequence != 0 ||
            incoming.Length > 0 && incoming[^1].Sequence < _lastQueuedSequence)
        { _lastQueuedSequence = 0; _pending.Clear(); History.Clear(); }
        foreach (DeviceConnectionEvent item in incoming.Where(item => item.Sequence > _lastQueuedSequence))
            if (ids.Contains(item.DeviceId)) Queue(item);
        if (incoming.Length > 0) _lastQueuedSequence = incoming[^1].Sequence;
    }

    private void Queue(DeviceConnectionEvent item)
    {
        if (!_pending.TryGetValue(item.DeviceId, out var queue)) _pending[item.DeviceId] = queue = [];
        queue.Add(item);
        if (queue.Count > 128) queue.RemoveAt(0);
    }

    public IReadOnlyList<RadarDetection> Advance(double seconds, DateTimeOffset now)
    {
        List<RadarDetection> detections = [];
        if (seconds <= 0 || !double.IsFinite(seconds) || _sources.Count == 0) return detections;
        if (!_started)
        {
            _started = true;
            Detect(_sources[0], now, detections);
        }

        double remaining = seconds * 45;
        while (remaining > 0)
        {
            double step = Math.Min(remaining, 360 - _angle);
            double next = _angle + step;
            for (int index = 1; index < _sources.Count; index++)
            {
                double bearing = index * 360.0 / _sources.Count;
                if (bearing > _angle && bearing <= next)
                    Detect(_sources[index], now, detections);
            }
            _angle = next;
            Rotation += step;
            remaining -= step;
            if (_angle >= 360)
            {
                _angle = 0;
                Detect(_sources[0], now, detections);
            }
        }
        return detections;
    }

    private void Detect(SensorDevice sensor, DateTimeOffset now, List<RadarDetection> detections)
    {
        _readings[sensor.Id] = sensor;
        if (!_pending.Remove(sensor.Id, out var queue)) return;
        foreach (DeviceConnectionEvent item in queue)
        {
            RadarDetection detection = ToDetection(item);
            detections.Add(detection);
            AddHistory(detection);
        }
    }

    private static RadarDetection ToDetection(DeviceConnectionEvent item) =>
        new(item.DeviceId, item.DeviceName, item.Level, item.Message, item.Timestamp, item.SignalStrength);

    private void AddHistory(RadarDetection detection)
    {
        if (History.Contains(detection)) return;
        History.Insert(0, detection);
        History.Sort((left, right) => right.Timestamp.CompareTo(left.Timestamp));
        if (History.Count > 8) History.RemoveRange(8, History.Count - 8);
    }
}
