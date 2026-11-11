using SmartX.Contracts;

namespace SmartX.Services;

/// <summary>Counts distinct resolved fault episodes, not repeated clicks in one episode.</summary>
internal static class ResponsePatternIndex
{
    private static readonly TimeSpan ResponseWindow = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan HistoryWindow = TimeSpan.FromDays(30);

    public static LearnedResponsePattern[] Build(IReadOnlyCollection<SensorDevice> devices,
        IReadOnlyCollection<FaultIncident> incidents, IReadOnlyCollection<RecordedSearch> searches,
        IReadOnlyCollection<DeviceCommand> commands, DateTimeOffset now)
    {
        var byId = devices.ToDictionary(device => device.Id);
        var undone = commands.Where(command => command.IsUndo && !command.IsAutomatic &&
                command.UndoesCommandId.HasValue)
            .Select(command => command.UndoesCommandId!.Value).ToHashSet();
        var results = new List<LearnedResponsePattern>();

        foreach (var group in incidents.Where(incident => incident.Resolved.HasValue &&
            incident.Resolved <= now && incident.Started >= now - HistoryWindow)
            .GroupBy(incident => (incident.DeviceId, incident.Metric)))
        {
            if (!byId.TryGetValue(group.Key.DeviceId, out SensorDevice? source)) continue;
            int total = group.Count();
            var evidenceByTarget = new Dictionary<Guid, TargetEvidence>();

            foreach (FaultIncident incident in group)
            {
                DateTimeOffset end = incident.Started.Add(ResponseWindow);
                if (incident.Resolved!.Value < end) end = incident.Resolved.Value;

                var searchTimes = searches.Where(search => !search.IsFilterOnly &&
                        search.MatchedDeviceIds is { Length: > 0 and <= 4 } &&
                        search.Time >= incident.Started && search.Time <= end)
                    .SelectMany(search => search.MatchedDeviceIds!.Distinct()
                        .Select(deviceId => (DeviceId: deviceId, search.Time)))
                    .GroupBy(hit => hit.DeviceId)
                    .ToDictionary(hits => hits.Key, hits => hits.Select(hit => hit.Time).ToArray());

                foreach (var (targetId, times) in searchTimes)
                {
                    if (!IsRelatedActuator(source, targetId, byId)) continue;
                    TargetEvidence evidence = GetEvidence(evidenceByTarget, targetId);
                    evidence.SearchEpisodes++;
                    evidence.LastEvidenceAt = Later(evidence.LastEvidenceAt, times.Max());
                }

                var firstResponses = commands.Where(command => !command.IsUndo && !command.IsAutomatic &&
                        !undone.Contains(command.Id) && command.PreviousState != command.CurrentState &&
                        command.Action is "activate" or "deactivate" &&
                        command.Timestamp >= incident.Started && command.Timestamp <= end)
                    .OrderBy(command => command.Timestamp)
                    .GroupBy(command => command.DeviceId)
                    .Select(responses => responses.First());

                foreach (DeviceCommand response in firstResponses)
                {
                    if (!IsRelatedActuator(source, response.DeviceId, byId)) continue;
                    TargetEvidence evidence = GetEvidence(evidenceByTarget, response.DeviceId);
                    if (response.Action == "activate") evidence.ActivationEpisodes++;
                    else evidence.DeactivationEpisodes++;
                    if (searchTimes.TryGetValue(response.DeviceId, out DateTimeOffset[]? times) &&
                        times.Any(time => time <= response.Timestamp))
                    {
                        if (response.Action == "activate") evidence.SearchesBeforeActivation++;
                        else evidence.SearchesBeforeDeactivation++;
                    }
                    evidence.LastEvidenceAt = Later(evidence.LastEvidenceAt, response.Timestamp);
                }
            }

            foreach (var (targetId, evidence) in evidenceByTarget)
            {
                SensorDevice target = byId[targetId];
                if (evidence.ActivationEpisodes > 0)
                    results.Add(Pattern(source, target, group.Key.Metric, "activate", total,
                        evidence.ActivationEpisodes, evidence.SearchEpisodes,
                        evidence.SearchesBeforeActivation, evidence.LastEvidenceAt));
                if (evidence.DeactivationEpisodes > 0)
                    results.Add(Pattern(source, target, group.Key.Metric, "deactivate", total,
                        evidence.DeactivationEpisodes, evidence.SearchEpisodes,
                        evidence.SearchesBeforeDeactivation, evidence.LastEvidenceAt));
                if (evidence.ActivationEpisodes == 0 && evidence.DeactivationEpisodes == 0 &&
                    evidence.SearchEpisodes > 0)
                    results.Add(Pattern(source, target, group.Key.Metric, null, total,
                        0, evidence.SearchEpisodes, 0, evidence.LastEvidenceAt));
            }
        }

        return results.OrderBy(pattern => pattern.Status switch
            { "ready" => 0, "lookup" => 1, "learning" => 2, _ => 3 })
            .ThenByDescending(pattern => pattern.PatternConfidencePercent)
            .ThenByDescending(pattern => pattern.CommandEpisodes)
            .ThenByDescending(pattern => pattern.SearchEpisodes)
            .ThenByDescending(pattern => pattern.LastEvidenceAt).ToArray();
    }

    private static LearnedResponsePattern Pattern(SensorDevice source, SensorDevice target,
        string metric, string? action, int total, int commands, int searches,
        int searchesBeforeCommand, DateTimeOffset last)
    {
        int support = commands > 0 ? commands : searches;
        int confidence = (int)Math.Round(100d * (support + 1) / (total + 2));
        bool repeatedCommands = commands >= 2 && commands * 5 >= total * 3;
        bool repeatedSearches = searches >= 2 && searches * 5 >= total * 3;
        string status = target.Status == "offline" ? "unavailable" : repeatedCommands ? "ready"
            : repeatedSearches ? "lookup" : "learning";
        return new(source.Id, source.Name, metric, target.Id, target.Name, action,
            total, commands, searches, searchesBeforeCommand, confidence, status, last);
    }

    private static bool IsRelatedActuator(SensorDevice source, Guid targetId,
        IReadOnlyDictionary<Guid, SensorDevice> devices) =>
        devices.TryGetValue(targetId, out SensorDevice? target) && target.Category == "Actuator" &&
        DeploymentLocation.Parse(source.Location)[0].Equals(DeploymentLocation.Parse(target.Location)[0],
            StringComparison.OrdinalIgnoreCase);

    private static TargetEvidence GetEvidence(Dictionary<Guid, TargetEvidence> index, Guid targetId)
    {
        if (!index.TryGetValue(targetId, out TargetEvidence? evidence))
            index[targetId] = evidence = new TargetEvidence();
        return evidence;
    }

    private static DateTimeOffset Later(DateTimeOffset first, DateTimeOffset second) =>
        first > second ? first : second;

    private sealed class TargetEvidence
    {
        public int SearchEpisodes;
        public int ActivationEpisodes;
        public int DeactivationEpisodes;
        public int SearchesBeforeActivation;
        public int SearchesBeforeDeactivation;
        public DateTimeOffset LastEvidenceAt;
    }
}
