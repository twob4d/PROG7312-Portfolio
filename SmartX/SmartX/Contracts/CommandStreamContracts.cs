namespace SmartX.Contracts;

public sealed record DeviceCommandRequest(Guid DeviceId, string Action,
    string? Reason = null, int? DurationSeconds = null);
public sealed record StreamSearchRequest(string Query, string? Category, string? Alert);
public sealed record RecordedSearch(string Query, DateTimeOffset Time, Guid[]? MatchedDeviceIds = null,
    string? Category = null, string? Alert = null, bool IsFilterOnly = false);
public sealed record DeviceCommand(Guid Id, Guid DeviceId, string DeviceName, string Action,
    bool PreviousState, bool CurrentState, DateTimeOffset Timestamp, bool IsUndo = false,
    Guid? UndoesCommandId = null, string? Reason = null, DateTimeOffset? ExpiresAt = null,
    bool IsAutomatic = false);
public sealed record TimedOverride(Guid DeviceId, Guid CommandId, bool PreviousState,
    DateTimeOffset ExpiresAt, string? Reason);
public sealed record SearchInsight(string Query, Guid DeviceId, string DeviceName,
    string Message, string Kind, int PriorSearches);
public sealed record StreamAlert(Guid DeviceId, string DeviceName, string Code, string Message,
    string Severity, DateTimeOffset Timestamp);
public sealed record SuggestedAction(Guid DeviceId, string DeviceName, string Title, string Reason,
    string? Command, int EvidenceCount)
{
    public string Kind { get; init; } = "inspect";
    public Guid? SourceDeviceId { get; init; }
    public string? Metric { get; init; }
    public int HistoricalIncidents { get; init; }
    public int SearchEpisodes { get; init; }
    public int? PatternConfidencePercent { get; init; }
    public int Urgency { get; init; }
}
public sealed record LearnedResponsePattern(Guid SourceDeviceId, string SourceName, string Metric,
    Guid TargetDeviceId, string TargetName, string? Action, int HistoricalIncidents,
    int CommandEpisodes, int SearchEpisodes, int SearchesBeforeCommand,
    int PatternConfidencePercent, string Status,
    DateTimeOffset LastEvidenceAt);
public sealed record StreamReading(Guid DeviceId, string DeviceName, DeviceTelemetry Reading);
public sealed record CommandStreamSnapshot(SensorDevice[] Devices, StreamReading[] Readings,
    DeviceCommand[] Commands, StreamAlert[] Alerts, SuggestedAction[] Suggestions,
    int PendingTelemetry, int PendingCriticalAlerts, bool CanUndo, int RecordedSearches)
{
    public Dictionary<Guid, bool> ControlStates { get; init; } = [];
    public SensorDevice[] CommandTargets { get; init; } = [];
    public SensorDevice[] TelemetrySources { get; init; } = [];
    public TimedOverride[] ActiveOverrides { get; init; } = [];
    public RecordedSearch[] RecentSearches { get; init; } = [];
    public SearchInsight[] SearchInsights { get; init; } = [];
    public LearnedResponsePattern[] LearnedPatterns { get; init; } = [];
    public int ResolvedIncidents { get; init; }
}
