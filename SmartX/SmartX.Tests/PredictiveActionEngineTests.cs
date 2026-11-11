using SmartX.Contracts;
using SmartX.Services;
using Xunit;

namespace SmartX.Tests;

public sealed class PredictiveActionEngineTests
{
    private static readonly Guid SourceId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid ActuatorId = Guid.Parse("00000000-0000-0000-0000-000000000003");
    private static readonly DateTimeOffset Now = new(2026, 10, 12, 10, 0, 0, TimeSpan.Zero);
    private static readonly SensorDevice Source = new(SourceId, "Reservoir Alpha", "AA:00:00:00:00:01",
        "Hydroponics - Zone 01", "Environment", "online", 95, Now);
    private static readonly SensorDevice Actuator = new(ActuatorId, "Valve Controller", "AA:00:00:00:00:03",
        "Hydroponics - Zone 02", "Actuator", "online", 95, Now);

    [Fact]
    public void TwoDistinctIncidentsProduceExplainedProactiveCommand()
    {
        var (incidents, searches, commands) = History();
        SuggestedAction insight = Assert.Single(Analyze(incidents, searches, commands, [Reading(24, Now)]));

        Assert.Equal("proactive", insight.Kind);
        Assert.Equal("activate", insight.Command);
        Assert.Equal(ActuatorId, insight.DeviceId);
        Assert.Equal(2, insight.EvidenceCount);
        Assert.Contains("2 separate earlier", insight.Reason);
        Assert.Contains("2 of those incidents", insight.Reason);
    }

    [Fact]
    public void RepeatedCommandsInOneIncidentDoNotCountAsTwoIncidents()
    {
        var (incidents, searches, commands) = History();
        SuggestedAction insight = Assert.Single(Analyze([incidents[0]], [searches[0]],
            [commands[0], commands[0] with { Id = Guid.NewGuid(), Timestamp = commands[0].Timestamp.AddSeconds(1) }],
            [Reading(24, Now)]));

        Assert.Null(insight.Command);
        Assert.Equal(1, insight.EvidenceCount);
    }

    [Fact]
    public void UndoneCommandDoesNotSupportRecommendation()
    {
        var (incidents, searches, commands) = History();
        var undo = new DeviceCommand(Guid.NewGuid(), ActuatorId, Actuator.Name, "deactivate",
            true, false, commands[1].Timestamp.AddSeconds(1), true, commands[1].Id);
        SuggestedAction insight = Assert.Single(Analyze(incidents, searches, [.. commands, undo], [Reading(24, Now)]));

        Assert.Null(insight.Command);
        Assert.Equal("search-pattern", insight.Kind);
        Assert.Equal(2, insight.EvidenceCount);
    }

    [Fact]
    public void RelevantSearchHistoryBreaksTieBetweenSupportedActuators()
    {
        var (incidents, _, commands) = History();
        Guid alternateId = Guid.Parse("00000000-0000-0000-0000-000000000006");
        SensorDevice alternate = Actuator with { Id = alternateId, Name = "Pump A" };
        DeviceCommand[] alternateCommands = commands.Select(c => c with
        {
            Id = Guid.NewGuid(), DeviceId = alternateId, DeviceName = alternate.Name
        }).ToArray();
        RecordedSearch[] alternateSearches = incidents.Select(i =>
            new RecordedSearch("Pump A", i.Started.AddMinutes(1), [alternateId])).ToArray();

        SuggestedAction insight = Assert.Single(Analyze(incidents, alternateSearches,
            [.. commands, .. alternateCommands], [Reading(24, Now)], [Source, Actuator, alternate]));

        Assert.Equal(alternateId, insight.DeviceId);
        Assert.Equal("activate", insight.Command);
        Assert.Contains("2 of those incidents", insight.Reason);
    }

    [Fact]
    public void DifferentFacilityActuatorIsNotRecommended()
    {
        var (incidents, searches, commands) = History();
        SensorDevice otherFacility = Actuator with { Location = "Storage - Zone 02" };
        SuggestedAction insight = Assert.Single(Analyze(incidents, searches, commands,
            [Reading(24, Now)], [Source, otherFacility]));

        Assert.Null(insight.Command);
        Assert.Equal(0, insight.EvidenceCount);
    }

    [Fact]
    public void CriticalFaultWithoutHistoryCallsForInspection()
    {
        var alert = new StreamAlert(SourceId, Source.Name, "moisture", "Critical moisture: 12%", "critical", Now);
        SuggestedAction insight = Assert.Single(Analyze([], [], [], [Reading(12, Now)], alerts: [alert]));

        Assert.Equal("inspect", insight.Kind);
        Assert.Null(insight.Command);
        Assert.Contains("Inspect Reservoir Alpha", insight.Title);
    }

    [Fact]
    public void EarlyTrendRequiresConsistentMovement()
    {
        DeviceTelemetry[] falling = [Reading(29, Now.AddMinutes(-2)), Reading(27, Now.AddMinutes(-1)), Reading(25, Now)];
        DeviceTelemetry[] bouncing = [Reading(29, Now.AddMinutes(-2)), Reading(21, Now.AddMinutes(-1)), Reading(25, Now)];

        Assert.Contains("fell from 29", Assert.Single(Analyze([], [], [], falling)).Reason);
        Assert.Empty(Analyze([], [], [], bouncing));
    }

    [Fact]
    public void SearchesAcrossResolvedIncidentsProduceLookupSuggestionWithoutCommand()
    {
        var (incidents, searches, _) = History();
        SuggestedAction insight = Assert.Single(Analyze(incidents, searches, [], [Reading(24, Now)]));

        Assert.Equal("search-pattern", insight.Kind);
        Assert.Equal(2, insight.EvidenceCount);
        Assert.Null(insight.Command);
        Assert.Contains("2 separate earlier incidents", insight.Reason);
    }

    [Fact]
    public void SearchImmediatelyExplainsRelatedLiveFaultAndPreviousLookups()
    {
        var alert = new StreamAlert(SourceId, Source.Name, "moisture", "Critical moisture: 12%", "critical", Now);
        var recent = new Dictionary<(Guid DeviceId, string Metric), DeviceTelemetry[]>
        { [(SourceId, "moisture")] = [Reading(12, Now)] };
        RecordedSearch[] searches = [new("Valve", Now.AddMinutes(-2), [ActuatorId]),
            new("Valve", Now.AddSeconds(-1), [ActuatorId])];

        SearchInsight insight = Assert.Single(PredictiveActionEngine.BuildSearchInsights(
            [Source, Actuator], [alert], searches, recent, new Dictionary<Guid, bool>(), Now));

        Assert.Equal("fault", insight.Kind);
        Assert.Equal(1, insight.PriorSearches);
        Assert.Contains("Reservoir Alpha", insight.Message);
        Assert.Contains("Critical moisture", insight.Message);
    }

    [Fact]
    public void PowerIncidentsLearnDeactivationOfRelatedRelay()
    {
        Guid powerId = Guid.NewGuid();
        Guid relayId = Guid.NewGuid();
        SensorDevice power = Source with { Id = powerId, Name = "Main Inverter", Category = "Power", Location = "Utilities - Node 01" };
        SensorDevice relay = Actuator with { Id = relayId, Name = "Smart Relay", Location = "Utilities - Node 02" };
        DateTimeOffset first = Now.AddDays(-2), second = Now.AddDays(-1);
        FaultIncident[] incidents = [new(Guid.NewGuid(), powerId, "power", first, first.AddMinutes(4)),
            new(Guid.NewGuid(), powerId, "power", second, second.AddMinutes(4))];
        RecordedSearch[] searches = [new("Relay", first.AddMinutes(1), [relayId]),
            new("Relay", second.AddMinutes(1), [relayId])];
        DeviceCommand[] commands = [new(Guid.NewGuid(), relayId, relay.Name, "deactivate", true, false, first.AddMinutes(2)),
            new(Guid.NewGuid(), relayId, relay.Name, "deactivate", true, false, second.AddMinutes(2))];
        var alert = new StreamAlert(powerId, power.Name, "power", "Critical power: 760 W", "critical", Now);
        var recent = new Dictionary<(Guid DeviceId, string Metric), DeviceTelemetry[]>
        { [(powerId, "power")] = [new(powerId, "power", Now, null, 760, null)] };

        SuggestedAction suggestion = Assert.Single(PredictiveActionEngine.Build([power, relay], [alert],
            incidents, searches, commands, recent, new Dictionary<Guid, bool> { [relayId] = true }, Now));
        LearnedResponsePattern pattern = Assert.Single(PredictiveActionEngine.BuildPatterns(
            [power, relay], incidents, searches, commands, Now));

        Assert.Equal("deactivate", suggestion.Command);
        Assert.Equal("learned", suggestion.Kind);
        Assert.Equal(75, suggestion.PatternConfidencePercent);
        Assert.Equal("ready", pattern.Status);
        Assert.Equal(2, pattern.SearchesBeforeCommand);
    }

    [Fact]
    public void TwoResponsesAmongManyIncidentsAreNotEnoughForCommandSuggestion()
    {
        var (twoIncidents, searches, commands) = History();
        FaultIncident[] incidents = [.. twoIncidents, .. Enumerable.Range(3, 6).Select(day =>
            new FaultIncident(Guid.NewGuid(), SourceId, "moisture", Now.AddDays(-day),
                Now.AddDays(-day).AddMinutes(3)))];

        SuggestedAction suggestion = Assert.Single(Analyze(incidents, searches, commands, [Reading(24, Now)]));
        LearnedResponsePattern pattern = Assert.Single(PredictiveActionEngine.BuildPatterns(
            [Source, Actuator], incidents, searches, commands, Now));

        Assert.Null(suggestion.Command);
        Assert.Equal("learning", pattern.Status);
        Assert.Equal(8, pattern.HistoricalIncidents);
    }

    [Fact]
    public void BroadFilterSearchesCannotTrainDeviceLookupPattern()
    {
        var (incidents, searches, _) = History();
        RecordedSearch[] filters = searches.Select(search => search with { Query = "", IsFilterOnly = true }).ToArray();

        Assert.Empty(PredictiveActionEngine.BuildPatterns([Source, Actuator], incidents, filters, [], Now));
        Assert.Null(Assert.Single(Analyze(incidents, filters, [], [Reading(24, Now)])).Command);
    }

    [Fact]
    public void PlannedTimedReturnDoesNotEraseManualResponseEvidence()
    {
        var (incidents, searches, commands) = History();
        DeviceCommand timedReturn = new(Guid.NewGuid(), ActuatorId, Actuator.Name, "deactivate",
            true, false, commands[0].Timestamp.AddMinutes(1), true, commands[0].Id,
            "Timed override expired", IsAutomatic: true);

        LearnedResponsePattern pattern = Assert.Single(PredictiveActionEngine.BuildPatterns(
            [Source, Actuator], incidents, searches, [.. commands, timedReturn], Now));

        Assert.Equal("ready", pattern.Status);
        Assert.Equal(2, pattern.CommandEpisodes);
    }

    [Fact]
    public void ConsistentTrendForecastsThresholdBeforeCriticalAlert()
    {
        DeviceTelemetry[] trend = [Reading(40, Now.AddSeconds(-90)),
            Reading(37, Now.AddSeconds(-45)), Reading(34, Now)];

        SuggestedAction suggestion = Assert.Single(Analyze([], [], [], trend));

        Assert.Equal("proactive", suggestion.Kind);
        Assert.Contains("projects moisture below 20%", suggestion.Reason);
    }

    private static SuggestedAction[] Analyze(FaultIncident[] incidents, RecordedSearch[] searches,
        DeviceCommand[] commands, DeviceTelemetry[] readings, SensorDevice[]? devices = null,
        StreamAlert[]? alerts = null)
    {
        var recent = new Dictionary<(Guid DeviceId, string Metric), DeviceTelemetry[]>
        {
            [(SourceId, "moisture")] = readings
        };
        return PredictiveActionEngine.Build(devices ?? [Source, Actuator], alerts ?? [], incidents,
            searches, commands, recent, new Dictionary<Guid, bool>(), Now);
    }

    private static DeviceTelemetry Reading(float moisture, DateTimeOffset at) =>
        new(SourceId, "moisture", at, moisture, null, null);

    private static (FaultIncident[] Incidents, RecordedSearch[] Searches, DeviceCommand[] Commands) History()
    {
        DateTimeOffset first = Now.AddDays(-2);
        DateTimeOffset second = Now.AddDays(-1);
        FaultIncident[] incidents = [
            new(Guid.NewGuid(), SourceId, "moisture", first, first.AddMinutes(4)),
            new(Guid.NewGuid(), SourceId, "moisture", second, second.AddMinutes(4))
        ];
        RecordedSearch[] searches = [
            new("Valve", first.AddMinutes(1), [ActuatorId]),
            new("Valve", second.AddMinutes(1), [ActuatorId])
        ];
        DeviceCommand[] commands = [
            new(Guid.NewGuid(), ActuatorId, Actuator.Name, "activate", false, true, first.AddMinutes(2)),
            new(Guid.NewGuid(), ActuatorId, Actuator.Name, "activate", false, true, second.AddMinutes(2))
        ];
        return (incidents, searches, commands);
    }
}
