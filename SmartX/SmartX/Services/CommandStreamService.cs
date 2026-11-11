using SmartX.Contracts;
using System.Text.Json;

namespace SmartX.Services;

/// <summary>In-memory command and telemetry indexes for the simulated gateway.</summary>
public sealed class CommandStreamService : BackgroundService
{
    private readonly object _sync = new();
    private readonly SemaphoreSlim _arrival = new(0, 1);
    private readonly SensorRegistry _registry;
    private readonly TelemetryService _telemetry;
    public Queue<DeviceTelemetry> TelemetryQueue { get; } = new();
    public PriorityQueue<DeviceTelemetry, int> CriticalAlertQueue { get; } = new();
    public Stack<DeviceCommand> CommandUndoStack { get; } = new();
    public Dictionary<Guid, SensorDevice> DeviceRegistry { get; } = new();
    public SortedDictionary<DateTimeOffset, List<DeviceTelemetry>> SensorTimeline { get; } = new();
    public HashSet<Guid> DisconnectedNodes { get; } = [];
    private readonly HashSet<string> _activeErrors = [];
    private readonly Dictionary<Guid, bool> _commandStates = [];
    private readonly Dictionary<Guid, TimedOverride> _activeOverrides = [];
    private readonly List<DeviceCommand> _commands = [];
    private readonly List<RecordedSearch> _searches = [];
    private readonly List<FaultIncident> _incidents = [];
    private readonly Dictionary<string, Guid> _activeIncidentIds = [];
    private readonly Dictionary<(Guid DeviceId, string Metric), Queue<DeviceTelemetry>> _recentReadings = [];
    private readonly Dictionary<(Guid DeviceId, string Metric), DateTimeOffset> _lastProcessedByMetric = [];
    private readonly Dictionary<string, StreamAlert> _alerts = [];
    private readonly string? _storageFile;
    private const int MaxTimeline = 2_048;
    private int _timelineCount;

    public CommandStreamService(SensorRegistry registry, TelemetryService telemetry, IConfiguration configuration)
    {
        _registry = registry;
        _telemetry = telemetry;
        string directory = Path.GetFullPath(configuration["Storage:Path"] ?? "App_Data");
        Directory.CreateDirectory(directory);
        _storageFile = Path.Combine(directory, "command-stream.json");
        if (File.Exists(_storageFile))
        {
            CommandStreamState? saved = JsonSerializer.Deserialize<CommandStreamState>(File.ReadAllText(_storageFile));
            if (saved is not null)
            {
                _commands.AddRange(saved.Commands);
                _searches.AddRange(saved.Searches);
                _incidents.AddRange(saved.Incidents ?? []);
                foreach (var incident in _incidents.Where(i => !i.Resolved.HasValue))
                    _activeIncidentIds[$"{incident.DeviceId}:{incident.Metric}"] = incident.Id;
                foreach (var state in saved.States) _commandStates[state.Key] = state.Value;
                foreach (var state in saved.States) _telemetry.SetActuatorState(state.Key, state.Value);
                foreach (var command in saved.UndoStack.Reverse()) CommandUndoStack.Push(command);
                foreach (var timed in saved.Overrides ?? []) _activeOverrides[timed.DeviceId] = timed;
            }
        }
        foreach (var sensor in registry.GetSensors()) DeviceRegistry[sensor.Id] = sensor;
        foreach (var packet in telemetry.GetRecentPackets().TakeLast(MaxTimeline)) TelemetryQueue.Enqueue(packet);
        DrainQueues();
        ExpireOverrides(DateTimeOffset.UtcNow);
        telemetry.PacketAccepted += Enqueue;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (true)
            {
                await _arrival.WaitAsync(TimeSpan.FromSeconds(1), stoppingToken);
                lock (_sync)
                {
                    DrainQueues();
                    ExpireOverrides(DateTimeOffset.UtcNow);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    private void Enqueue(DeviceTelemetry packet)
    {
        lock (_sync)
        {
            TelemetryQueue.Enqueue(packet);
            if (IsCritical(packet))
            {
                CriticalAlertQueue.Enqueue(packet, 0);
                DrainCriticalAlerts();
            }
            if (_arrival.CurrentCount == 0) _arrival.Release();
        }
    }

    private static bool IsCritical(DeviceTelemetry packet) =>
        packet.Metric == "moisture" && packet.FloatValue < 20 ||
        packet.Metric == "power" && packet.IntValue > 700 ||
        packet.Metric == "temperature" && (packet.FloatValue < 0 || packet.FloatValue > 40);

    private void DrainQueues()
    {
        DrainCriticalAlerts();
        while (TelemetryQueue.TryDequeue(out var packet)) ApplyReading(packet);
    }

    private void DrainCriticalAlerts()
    {
        // Critical packets bypass ordinary packets still waiting in the FIFO queue.
        while (CriticalAlertQueue.TryDequeue(out var packet, out _)) ApplyReading(packet);
    }

    private void ApplyReading(DeviceTelemetry packet)
    {
        if (!DeviceRegistry.ContainsKey(packet.SensorId))
        {
            SensorDevice? device = _registry.Find(packet.SensorId);
            if (device is null) return;
            DeviceRegistry[device.Id] = device;
        }
        if (!SensorTimeline.TryGetValue(packet.Timestamp, out var atTime))
            SensorTimeline[packet.Timestamp] = atTime = [];
        if (atTime.Contains(packet)) return; // Already handled via the priority queue.
        var recentKey = (packet.SensorId, packet.Metric);
        bool newest = !_lastProcessedByMetric.TryGetValue(recentKey, out DateTimeOffset last) || packet.Timestamp >= last;
        if (newest)
        {
            _lastProcessedByMetric[recentKey] = packet.Timestamp;
            string key = $"{packet.SensorId}:{packet.Metric}";
            if (IsCritical(packet))
            {
                if (_activeErrors.Add(key))
                {
                    _alerts[key] = new(packet.SensorId, DeviceRegistry[packet.SensorId].Name,
                        packet.Metric, $"Critical {packet.Metric}: {packet.DisplayValue}", "critical", packet.Timestamp);
                    if (!_activeIncidentIds.ContainsKey(key))
                        StartIncident(key, packet.SensorId, packet.Metric, packet.Timestamp);
                }
                else if (_alerts.TryGetValue(key, out var existing))
                    _alerts[key] = existing with { Message = $"Critical {packet.Metric}: {packet.DisplayValue}" };
            }
            else if (_activeErrors.Remove(key))
            {
                _alerts.Remove(key);
                ResolveIncident(key, packet.Timestamp);
            }

            if (!_recentReadings.TryGetValue(recentKey, out var recent))
                _recentReadings[recentKey] = recent = new Queue<DeviceTelemetry>();
            recent.Enqueue(packet);
            if (recent.Count > 4) recent.Dequeue();
        }

        atTime.Add(packet);
        _timelineCount++;
        while (_timelineCount > MaxTimeline)
        {
            DateTimeOffset first = SensorTimeline.First().Key;
            SensorTimeline[first].RemoveAt(0);
            _timelineCount--;
            if (SensorTimeline[first].Count == 0) SensorTimeline.Remove(first);
        }
    }

    private void UpdateDevices()
    {
        SensorDevice[] devices = _telemetry.GetSensors();
        lock (_sync)
        {
            foreach (var device in devices)
            {
                DeviceRegistry[device.Id] = device;
                if (device.Status == "offline")
                {
                    if (DisconnectedNodes.Add(device.Id))
                    {
                        _alerts[$"{device.Id}:disconnect"] = new(device.Id, device.Name, "disconnect", "Device disconnected", "critical", DateTimeOffset.UtcNow);
                    }
                }
                else if (DisconnectedNodes.Remove(device.Id))
                {
                    _alerts.Remove($"{device.Id}:disconnect");
                }
            }
        }
    }

    public CommandStreamSnapshot Snapshot(string? query = null, string? category = null, string? alert = null)
    {
        UpdateDevices();
        lock (_sync)
        {
            DrainQueues();
            ExpireOverrides(DateTimeOffset.UtcNow);
            var activeDeviceIds = _alerts.Values.Select(a => a.DeviceId).ToHashSet();
            SensorDevice[] devices = DeviceRegistry.Values
                .Where(d => string.IsNullOrWhiteSpace(query) || d.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    d.MacAddress.Contains(query, StringComparison.OrdinalIgnoreCase) || d.Location.Contains(query, StringComparison.OrdinalIgnoreCase))
                .Where(d => string.IsNullOrWhiteSpace(category) || d.Category.Equals(category, StringComparison.OrdinalIgnoreCase))
                .Where(d => string.IsNullOrWhiteSpace(alert) || alert == "all" ||
                    alert == "active" && activeDeviceIds.Contains(d.Id) ||
                    alert == "none" && !activeDeviceIds.Contains(d.Id))
                .OrderBy(d => d.Name).ToArray();
            var ids = devices.Select(d => d.Id).ToHashSet();
            StreamReading[] readings = SensorTimeline.Reverse()
                .SelectMany(pair => pair.Value.AsEnumerable().Reverse())
                .Where(p => ids.Contains(p.SensorId)).Take(80)
                .Select(p => new StreamReading(p.SensorId, DeviceRegistry[p.SensorId].Name, p)).ToArray();
            var recentReadings = _recentReadings.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray());
            DateTimeOffset now = DateTimeOffset.UtcNow;
            SensorDevice[] allDevices = DeviceRegistry.Values.ToArray();
            StreamAlert[] allAlerts = _alerts.Values.ToArray();
            LearnedResponsePattern[] patterns = PredictiveActionEngine.BuildPatterns(
                allDevices, _incidents, _searches, _commands, now);
            return new(devices, readings, _commands.TakeLast(40).Reverse().ToArray(),
                _alerts.Values.Where(a => ids.Contains(a.DeviceId)).OrderByDescending(a => a.Timestamp).ToArray(),
                PredictiveActionEngine.Build(allDevices, allAlerts,
                    _incidents, _searches, _commands, recentReadings,
                    _commandStates, now, patterns), TelemetryQueue.Count, CriticalAlertQueue.Count,
                CommandUndoStack.Count > 0, _searches.Count)
            { ControlStates = DeviceRegistry.Values.Where(d => d.Category == "Actuator")
                .ToDictionary(d => d.Id, d => _commandStates.GetValueOrDefault(d.Id)),
              CommandTargets = DeviceRegistry.Values.Where(d => d.Category == "Actuator").OrderBy(d => d.Name).ToArray(),
              TelemetrySources = DeviceRegistry.Values.Where(d => d.Category is "Environment" or "Power" && d.Status != "offline")
                  .OrderBy(d => d.Name).ToArray(),
              ActiveOverrides = _activeOverrides.Values.OrderBy(t => t.ExpiresAt).ToArray(),
              RecentSearches = _searches.TakeLast(6).Reverse().ToArray(),
              SearchInsights = PredictiveActionEngine.BuildSearchInsights(allDevices,
                  allAlerts, _searches, recentReadings, _commandStates, now, patterns),
              LearnedPatterns = patterns.Take(8).ToArray(),
              ResolvedIncidents = _incidents.Count(i => i.Resolved.HasValue) };
        }
    }

    public void RecordSearch(string? query, string? category = null, string? alert = null)
    {
        string trimmed = (query ?? "").Trim();
        trimmed = trimmed[..Math.Min(trimmed.Length, 100)];
        bool filterOnly = trimmed.Length == 0;
        if (filterOnly && string.IsNullOrWhiteSpace(category) && alert is null or "all") return;
        UpdateDevices();
        lock (_sync)
        {
            DrainQueues();
            HashSet<Guid> active = _alerts.Values.Select(item => item.DeviceId).ToHashSet();
            Guid[] matches = DeviceRegistry.Values.Where(d =>
                (string.IsNullOrWhiteSpace(category) || d.Category.Equals(category, StringComparison.OrdinalIgnoreCase)) &&
                (filterOnly || d.Name.Contains(trimmed, StringComparison.OrdinalIgnoreCase) ||
                 d.MacAddress.Contains(trimmed, StringComparison.OrdinalIgnoreCase) ||
                 d.Location.Contains(trimmed, StringComparison.OrdinalIgnoreCase)) &&
                (alert is null or "all" || alert == "active" && active.Contains(d.Id) ||
                    alert == "none" && !active.Contains(d.Id)))
                .Select(d => d.Id).ToArray();
            _searches.Add(new(trimmed, DateTimeOffset.UtcNow, matches, category, alert, filterOnly));
            if (_searches.Count > 500) _searches.RemoveAt(0);
            Persist();
        }
    }

    public DeviceCommand Issue(DeviceCommandRequest request)
    {
        UpdateDevices();
        lock (_sync)
        {
            ExpireOverrides(DateTimeOffset.UtcNow);
            if (!DeviceRegistry.TryGetValue(request.DeviceId, out var device)) throw new ArgumentException("Device not found.");
            if (device.Category != "Actuator") throw new ArgumentException("Manual commands require an actuator device.");
            if (device.Status == "offline") throw new ArgumentException("The device is offline. Try again when it reconnects.");
            if (request.Action is not ("activate" or "deactivate")) throw new ArgumentException("Choose activate or deactivate.");
            if (request.Reason?.Length > 140) throw new ArgumentException("Reason must be 140 characters or less.");
            if (request.DurationSeconds is < 1 or > 3600) throw new ArgumentException("Override duration must be between 1 and 3600 seconds.");
            if (_activeOverrides.ContainsKey(device.Id)) throw new ArgumentException("This device already has a timed override. Revert it before issuing another command.");
            bool prior = _commandStates.GetValueOrDefault(device.Id);
            bool next = request.Action == "activate";
            if (prior == next) throw new ArgumentException($"{device.Name} is already {(next ? "active" : "inactive")}. Choose the opposite action.");
            DateTimeOffset now = DateTimeOffset.UtcNow;
            DateTimeOffset? expires = request.DurationSeconds is int seconds ? now.AddSeconds(seconds) : null;
            var command = new DeviceCommand(Guid.NewGuid(), device.Id, device.Name, request.Action, prior, next,
                now, Reason: request.Reason?.Trim(), ExpiresAt: expires);
            _commandStates[device.Id] = next;
            _telemetry.SetActuatorState(device.Id, next);
            if (expires.HasValue)
                _activeOverrides[device.Id] = new(device.Id, command.Id, prior, expires.Value, command.Reason);
            _commands.Add(command);
            CommandUndoStack.Push(command);
            if (_commands.Count > 500) _commands.RemoveAt(0);
            Persist();
            return command;
        }
    }

    public DeviceCommand Undo()
    {
        lock (_sync)
        {
            ExpireOverrides(DateTimeOffset.UtcNow);
            if (!CommandUndoStack.TryPop(out var previous)) throw new InvalidOperationException("No command is available to undo.");
            _activeOverrides.Remove(previous.DeviceId);
            _commandStates[previous.DeviceId] = previous.PreviousState;
            _telemetry.SetActuatorState(previous.DeviceId, previous.PreviousState);
            var undo = new DeviceCommand(Guid.NewGuid(), previous.DeviceId, previous.DeviceName,
                previous.PreviousState ? "activate" : "deactivate", previous.CurrentState,
                previous.PreviousState, DateTimeOffset.UtcNow, true, previous.Id, "Operator reverted command");
            _commands.Add(undo);
            if (_commands.Count > 500) _commands.RemoveAt(0);
            Persist();
            return undo;
        }
    }

    public DeviceCommand RevertTimedOverride(Guid deviceId)
    {
        lock (_sync)
        {
            ExpireOverrides(DateTimeOffset.UtcNow);
            if (!_activeOverrides.Remove(deviceId, out TimedOverride? timed))
                throw new InvalidOperationException("No active timed override exists for this device.");
            DeviceCommand? original = _commands.LastOrDefault(c => c.Id == timed.CommandId);
            _commandStates[deviceId] = timed.PreviousState;
            _telemetry.SetActuatorState(deviceId, timed.PreviousState);
            RemoveUndoCommand(timed.CommandId);
            var undo = new DeviceCommand(Guid.NewGuid(), deviceId,
                original?.DeviceName ?? DeviceRegistry.GetValueOrDefault(deviceId)?.Name ?? "Actuator",
                timed.PreviousState ? "activate" : "deactivate", !timed.PreviousState,
                timed.PreviousState, DateTimeOffset.UtcNow, true, timed.CommandId, "Operator ended timed override");
            _commands.Add(undo);
            if (_commands.Count > 500) _commands.RemoveAt(0);
            Persist();
            return undo;
        }
    }

    private void ExpireOverrides(DateTimeOffset now)
    {
        bool changed = false;
        foreach (TimedOverride timed in _activeOverrides.Values.Where(t => t.ExpiresAt <= now).ToArray())
        {
            _activeOverrides.Remove(timed.DeviceId);
            DeviceCommand? original = _commands.LastOrDefault(c => c.Id == timed.CommandId);
            _commandStates[timed.DeviceId] = timed.PreviousState;
            _telemetry.SetActuatorState(timed.DeviceId, timed.PreviousState);
            RemoveUndoCommand(timed.CommandId);
            _commands.Add(new DeviceCommand(Guid.NewGuid(), timed.DeviceId,
                original?.DeviceName ?? DeviceRegistry.GetValueOrDefault(timed.DeviceId)?.Name ?? "Actuator",
                timed.PreviousState ? "activate" : "deactivate", !timed.PreviousState,
                timed.PreviousState, now, true, timed.CommandId, "Timed override expired", IsAutomatic: true));
            if (_commands.Count > 500) _commands.RemoveAt(0);
            changed = true;
        }
        if (changed) Persist();
    }

    private void RemoveUndoCommand(Guid commandId)
    {
        DeviceCommand[] remaining = CommandUndoStack.Where(c => c.Id != commandId).ToArray();
        CommandUndoStack.Clear();
        foreach (DeviceCommand command in remaining.Reverse()) CommandUndoStack.Push(command);
    }

    private void StartIncident(string key, Guid deviceId, string metric, DateTimeOffset at)
    {
        var incident = new FaultIncident(Guid.NewGuid(), deviceId, metric, at, null);
        _incidents.Add(incident);
        _activeIncidentIds[key] = incident.Id;
        if (_incidents.Count > 500)
        {
            int oldestResolved = _incidents.FindIndex(i => i.Resolved.HasValue);
            if (oldestResolved >= 0) _incidents.RemoveAt(oldestResolved);
        }
        Persist();
    }

    private void ResolveIncident(string key, DateTimeOffset at)
    {
        if (!_activeIncidentIds.Remove(key, out Guid id)) return;
        int index = _incidents.FindIndex(i => i.Id == id);
        if (index >= 0) _incidents[index] = _incidents[index] with { Resolved = at };
        Persist();
    }

    private void Persist()
    {
        if (_storageFile is null) return;
        string temporary = _storageFile + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(new CommandStreamState(
            _commands.ToArray(), _searches.ToArray(), new(_commandStates), CommandUndoStack.ToArray(),
            _incidents.ToArray(), _activeOverrides.Values.ToArray())));
        File.Move(temporary, _storageFile, overwrite: true);
    }

    private sealed record CommandStreamState(DeviceCommand[] Commands, RecordedSearch[] Searches,
        Dictionary<Guid, bool> States, DeviceCommand[] UndoStack, FaultIncident[]? Incidents = null,
        TimedOverride[]? Overrides = null);
}
