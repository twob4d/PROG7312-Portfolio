using SmartX.Contracts;

namespace SmartX.Services;

public sealed record FaultIncident(Guid Id, Guid DeviceId, string Metric,
    DateTimeOffset Started, DateTimeOffset? Resolved);

/// <summary>Combines live risk signals with responses observed in distinct prior incidents.</summary>
public static class PredictiveActionEngine
{
    private sealed record RiskSignal(SensorDevice Device, string Metric, string Message, bool Critical);

    public static LearnedResponsePattern[] BuildPatterns(
        IReadOnlyCollection<SensorDevice> devices,
        IReadOnlyCollection<FaultIncident> incidents,
        IReadOnlyCollection<RecordedSearch> searches,
        IReadOnlyCollection<DeviceCommand> commands,
        DateTimeOffset now) => ResponsePatternIndex.Build(devices, incidents, searches, commands, now);

    public static SuggestedAction[] Build(
        IReadOnlyCollection<SensorDevice> devices,
        IReadOnlyCollection<StreamAlert> activeAlerts,
        IReadOnlyCollection<FaultIncident> incidents,
        IReadOnlyCollection<RecordedSearch> searches,
        IReadOnlyCollection<DeviceCommand> commands,
        IReadOnlyDictionary<(Guid DeviceId, string Metric), DeviceTelemetry[]> recentReadings,
        IReadOnlyDictionary<Guid, bool> controlStates,
        DateTimeOffset now,
        IReadOnlyCollection<LearnedResponsePattern>? learnedPatterns = null)
    {
        var signals = CollectSignals(devices, activeAlerts, recentReadings, now);
        IReadOnlyCollection<LearnedResponsePattern> patterns = learnedPatterns ??
            BuildPatterns(devices, incidents, searches, commands, now);
        var results = new List<SuggestedAction>();
        foreach (var signal in signals)
        {
            LearnedResponsePattern[] related = patterns.Where(pattern =>
                pattern.SourceDeviceId == signal.Device.Id && pattern.Metric == signal.Metric).ToArray();
            LearnedResponsePattern? ready = related.Where(pattern => pattern.Status == "ready")
                .OrderByDescending(pattern => pattern.PatternConfidencePercent)
                .ThenByDescending(pattern => pattern.CommandEpisodes)
                .ThenByDescending(pattern => pattern.SearchesBeforeCommand)
                .FirstOrDefault();
            if (ready is not null && ready.Action is not null)
            {
                bool current = controlStates.GetValueOrDefault(ready.TargetDeviceId);
                bool desired = ready.Action == "activate";
                string title = current == desired
                    ? $"Verify {ready.TargetName} remains {(desired ? "active" : "inactive")}" :
                    $"Consider {(desired ? "activating" : "deactivating")} {ready.TargetName}";
                string reason = $"{signal.Message} After {ready.CommandEpisodes} separate earlier " +
                    $"{ready.SourceName} {ready.Metric} incidents, operators issued this response within 10 minutes " +
                    $"({ready.CommandEpisodes} of {ready.HistoricalIncidents} resolved incidents). " +
                    $"A search preceded the command in {ready.SearchesBeforeCommand} of those incidents. " +
                    $"Last matching activity: {ready.LastEvidenceAt.ToLocalTime():g}. Confirm conditions before acting.";
                results.Add(new(ready.TargetDeviceId, ready.TargetName, title, reason,
                    current == desired ? null : ready.Action, ready.CommandEpisodes)
                {
                    Kind = signal.Critical ? "learned" : "proactive",
                    SourceDeviceId = signal.Device.Id, Metric = signal.Metric,
                    HistoricalIncidents = ready.HistoricalIncidents,
                    SearchEpisodes = ready.SearchEpisodes,
                    PatternConfidencePercent = ready.PatternConfidencePercent,
                    Urgency = signal.Critical ? 2 : 1
                });
                continue;
            }

            LearnedResponsePattern? lookup = related.Where(pattern => pattern.Status == "lookup")
                .OrderByDescending(pattern => pattern.SearchEpisodes)
                .FirstOrDefault();
            if (lookup is not null)
            {
                results.Add(new(lookup.TargetDeviceId, lookup.TargetName,
                    $"Check {lookup.TargetName} for {signal.Device.Name}",
                    $"{signal.Message} Operators searched for {lookup.TargetName} after " +
                    $"{lookup.SearchEpisodes} of {lookup.HistoricalIncidents} separate earlier incidents on this sensor. " +
                    "This supports a proactive device lookup, but there is not enough consistent command history to suggest an override.",
                    null, lookup.SearchEpisodes)
                {
                    Kind = "search-pattern", SourceDeviceId = signal.Device.Id,
                    Metric = signal.Metric, HistoricalIncidents = lookup.HistoricalIncidents,
                    SearchEpisodes = lookup.SearchEpisodes,
                    PatternConfidencePercent = lookup.PatternConfidencePercent,
                    Urgency = signal.Critical ? 2 : 1
                });
                continue;
            }

            LearnedResponsePattern? learning = related.FirstOrDefault();
            string tail = learning is null
                ? "No repeated operator response has been learned for this sensor yet."
                : $"History links {learning.TargetName} to {learning.CommandEpisodes} commands and " +
                  $"{learning.SearchEpisodes} searches across {learning.HistoricalIncidents} resolved incidents; " +
                  "a consistent pattern needs more separate incidents.";
            results.Add(new(signal.Device.Id, signal.Device.Name,
                signal.Critical ? $"Inspect {signal.Device.Name}" : $"Watch {signal.Device.Name}",
                $"{signal.Message} {tail}", null, learning?.CommandEpisodes ?? 0)
            {
                Kind = signal.Critical ? "inspect" : "proactive",
                SourceDeviceId = signal.Device.Id, Metric = signal.Metric,
                HistoricalIncidents = learning?.HistoricalIncidents ?? 0,
                SearchEpisodes = learning?.SearchEpisodes ?? 0,
                Urgency = signal.Critical ? 2 : 1
            });
        }
        return results.OrderByDescending(s => s.Urgency)
            .ThenByDescending(s => s.Kind == "learned")
            .ThenByDescending(s => s.Kind == "proactive")
            .ThenByDescending(s => s.Kind == "search-pattern")
            .ThenByDescending(s => s.PatternConfidencePercent)
            .ThenByDescending(s => s.EvidenceCount).Take(8).ToArray();
    }

    private static RiskSignal[] CollectSignals(IReadOnlyCollection<SensorDevice> devices,
        IReadOnlyCollection<StreamAlert> activeAlerts,
        IReadOnlyDictionary<(Guid DeviceId, string Metric), DeviceTelemetry[]> recentReadings,
        DateTimeOffset now)
    {
        var byId = devices.ToDictionary(device => device.Id);
        var signals = new List<RiskSignal>();
        foreach (StreamAlert alert in activeAlerts)
            if (byId.TryGetValue(alert.DeviceId, out SensorDevice? device))
                signals.Add(new(device, alert.Code, alert.Message, true));

        foreach (var ((deviceId, metric), packets) in recentReadings)
        {
            if (!byId.TryGetValue(deviceId, out SensorDevice? device) || packets.Length == 0 ||
                signals.Any(signal => signal.Device.Id == deviceId && signal.Metric == metric)) continue;
            DeviceTelemetry[] readings = packets.OrderBy(packet => packet.Timestamp).ToArray();
            if (device.Status == "offline" || now - readings[^1].Timestamp > TimeSpan.FromMinutes(10)) continue;
            string? warning = ApproachingThreshold(readings) ?? ForecastThreshold(readings);
            if (warning is not null) signals.Add(new(device, metric, warning, false));
        }
        return signals.OrderByDescending(signal => signal.Critical).ToArray();
    }

    public static SearchInsight[] BuildSearchInsights(
        IReadOnlyCollection<SensorDevice> devices,
        IReadOnlyCollection<StreamAlert> activeAlerts,
        IReadOnlyCollection<RecordedSearch> searches,
        IReadOnlyDictionary<(Guid DeviceId, string Metric), DeviceTelemetry[]> recentReadings,
        IReadOnlyDictionary<Guid, bool> controlStates,
        DateTimeOffset now,
        IReadOnlyCollection<LearnedResponsePattern>? patterns = null)
    {
        RecordedSearch? latest = searches.LastOrDefault();
        if (latest is null || now - latest.Time > TimeSpan.FromMinutes(5)) return [];
        var byId = devices.ToDictionary(d => d.Id);
        string label = latest.IsFilterOnly ? "Your filters" : $"Your search for '{latest.Query}'";
        string queryLabel = latest.IsFilterOnly ? "Filtered devices" : latest.Query;
        if (latest.MatchedDeviceIds is not { Length: > 0 })
            return [new(queryLabel, Guid.Empty, "No matching device",
                $"{label} matched no registered devices. Try a device name, MAC address, location, or different filters.",
                "none", 0)];

        var insights = new List<SearchInsight>();
        foreach (Guid id in latest.MatchedDeviceIds.Distinct().Take(4))
        {
            if (!byId.TryGetValue(id, out var target)) continue;
            int prior = searches.Count(s => !s.IsFilterOnly && s.Time < latest.Time &&
                s.MatchedDeviceIds?.Contains(id) == true);
            LearnedResponsePattern? pattern = patterns?.Where(item => item.TargetDeviceId == id)
                .OrderByDescending(item => item.Status == "ready")
                .ThenByDescending(item => item.SearchEpisodes).FirstOrDefault();
            string historical = pattern is null ? "" :
                $" Historical link: {pattern.SourceName} {pattern.Metric}, " +
                $"{pattern.CommandEpisodes} command and {pattern.SearchEpisodes} search episodes.";
            StreamAlert? fault = activeAlerts.FirstOrDefault(a => a.DeviceId == id) ??
                activeAlerts.FirstOrDefault(a => byId.TryGetValue(a.DeviceId, out var source) &&
                    source.Category is "Environment" or "Power" && SameFacility(source, target));
            if (fault is not null)
            {
                insights.Add(new(queryLabel, id, target.Name,
                    $"{label} found {target.Name} while {fault.DeviceName} needs attention: {fault.Message} " +
                    $"Both are in {Facility(target)}. " +
                    (target.Category == "Actuator" ? $"Current override: {(controlStates.GetValueOrDefault(id) ? "active" : "inactive")}. " : "") +
                    $"Review the device before issuing a command.{historical}",
                    "fault", prior));
                continue;
            }
            var nearby = recentReadings.FirstOrDefault(pair => byId.TryGetValue(pair.Key.DeviceId, out var source) &&
                SameFacility(source, target) && pair.Value.Length > 0 &&
                now - pair.Value[^1].Timestamp <= TimeSpan.FromMinutes(10) &&
                (ApproachingThreshold(pair.Value) ?? ForecastThreshold(pair.Value)) is not null);
            if (nearby.Value is { Length: > 0 } && byId.TryGetValue(nearby.Key.DeviceId, out var nearbyDevice))
            {
                insights.Add(new(queryLabel, id, target.Name,
                    $"{label} found {target.Name} near {nearbyDevice.Name}, where " +
                    $"{ApproachingThreshold(nearby.Value) ?? ForecastThreshold(nearby.Value)} " +
                    $"Review their states before a critical alert develops.{historical}",
                    "watch", prior));
                continue;
            }
            insights.Add(new(queryLabel, id, target.Name,
                $"{target.Name} matched. There is no current critical or near-threshold signal " +
                $"linked to it in {Facility(target)}.{historical}", "clear", prior));
        }
        return insights.ToArray();
    }

    private static string? ApproachingThreshold(DeviceTelemetry[] readings)
    {
        DeviceTelemetry latest = readings[^1];
        DeviceTelemetry first = readings[0];
        if (latest.Metric == "moisture" && latest.FloatValue is float moisture)
        {
            bool falling = readings.Length >= 2 && first.FloatValue - moisture >= 3 &&
                readings.Zip(readings.Skip(1)).All(pair => pair.First.FloatValue > pair.Second.FloatValue);
            if (moisture is >= 20 and <= 30 && (moisture <= 24 || falling))
                return $"{latest.DisplayValue} moisture; critical below 20%." +
                    (falling ? $" It fell from {first.FloatValue:0.0}% across {readings.Length} readings." : "");
        }
        if (latest.Metric == "power" && latest.IntValue is int power)
        {
            bool rising = readings.Length >= 2 && power - first.IntValue >= 30 &&
                readings.Zip(readings.Skip(1)).All(pair => pair.First.IntValue < pair.Second.IntValue);
            if (power is >= 600 and <= 700 && (power >= 650 || rising))
                return $"{power} W; critical above 700 W." +
                    (rising ? $" It rose from {first.IntValue} W across {readings.Length} readings." : "");
        }
        if (latest.Metric == "temperature" && latest.FloatValue is float temperature)
        {
            bool trending = readings.Length >= 2 && Math.Abs(temperature - first.FloatValue!.Value) >= 2 &&
                (readings.Zip(readings.Skip(1)).All(pair => pair.First.FloatValue < pair.Second.FloatValue) ||
                 readings.Zip(readings.Skip(1)).All(pair => pair.First.FloatValue > pair.Second.FloatValue));
            if (temperature is >= 0 and <= 5 && (temperature <= 2 || trending) ||
                temperature is >= 35 and <= 40 && (temperature >= 38 || trending))
                return $"{latest.DisplayValue}; critical outside 0–40 °C." +
                    (trending ? $" It changed from {first.FloatValue:0.0} °C across {readings.Length} readings." : "");
        }
        return null;
    }

    private static string? ForecastThreshold(DeviceTelemetry[] readings)
    {
        if (readings.Length < 3) return null;
        double span = (readings[^1].Timestamp - readings[0].Timestamp).TotalSeconds;
        if (span is < 10 or > 600) return null;

        string metric = readings[^1].Metric;
        double[] values = metric switch
        {
            "moisture" or "temperature" when readings.All(reading => reading.FloatValue.HasValue) =>
                readings.Select(reading => (double)reading.FloatValue!.Value).ToArray(),
            "power" when readings.All(reading => reading.IntValue.HasValue) =>
                readings.Select(reading => (double)reading.IntValue!.Value).ToArray(),
            _ => []
        };
        if (values.Length == 0) return null;
        double[] seconds = readings.Select(reading => (reading.Timestamp - readings[0].Timestamp).TotalSeconds).ToArray();
        double meanTime = seconds.Average();
        double meanValue = values.Average();
        double denominator = seconds.Sum(value => Math.Pow(value - meanTime, 2));
        if (denominator <= 0) return null;
        double slope = seconds.Zip(values).Sum(pair => (pair.First - meanTime) * (pair.Second - meanValue)) /
            denominator;
        double explained = slope * slope * denominator;
        double variance = values.Sum(value => Math.Pow(value - meanValue, 2));
        if (variance <= 0 || explained / variance < .85) return null;

        double latest = values[^1];
        double threshold;
        string label;
        if (metric == "moisture" && latest is > 20 and <= 40 && slope < -.03)
        { threshold = 20; label = "moisture below 20%"; }
        else if (metric == "power" && latest is >= 500 and < 700 && slope > .4)
        { threshold = 700; label = "power above 700 W"; }
        else if (metric == "temperature" && latest is > 0 and <= 15 && slope < -.02)
        { threshold = 0; label = "temperature below 0 °C"; }
        else if (metric == "temperature" && latest is >= 25 and < 40 && slope > .02)
        { threshold = 40; label = "temperature above 40 °C"; }
        else return null;

        double secondsUntil = (threshold - latest) / slope;
        if (secondsUntil is < 10 or > 300) return null;
        return $"Latest {metric} is {readings[^1].DisplayValue}. A consistent trend across " +
            $"{readings.Length} recent readings projects {label} in about " +
            $"{Math.Max(1, (int)Math.Round(secondsUntil / 60))} minute(s). This is an estimate, not a measured fault.";
    }

    private static bool SameFacility(SensorDevice first, SensorDevice second) =>
        Facility(first).Equals(Facility(second), StringComparison.OrdinalIgnoreCase);
    private static string Facility(SensorDevice device) => DeploymentLocation.Parse(device.Location)[0];
}
