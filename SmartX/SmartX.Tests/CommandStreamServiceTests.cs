using Microsoft.Extensions.Configuration;
using SmartX.Contracts;
using SmartX.Services;
using Xunit;

namespace SmartX.Tests;

public sealed class CommandStreamServiceTests
{
    [Fact]
    public void CriticalPacketBypassesPendingFifoAndDuplicateAlertsAreSuppressed()
    {
        DirectoryInfo storage = Directory.CreateTempSubdirectory("smartx-command-test-");
        try
        {
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(
                new Dictionary<string, string?> { ["Storage:Path"] = storage.FullName }).Build();
            var registry = new SensorRegistry();
            var telemetry = new TelemetryService(registry, new IssueService());
            using var stream = new CommandStreamService(registry, telemetry, configuration);
            Guid sensorId = Guid.Parse("00000000-0000-0000-0000-000000000001");

            telemetry.Ingest(new TelemetryReadingRequest(sensorId, "moisture", FloatValue: 12));
            Assert.Single(stream.TelemetryQueue); // The ordinary worker has not run.
            Assert.Equal(0, stream.CriticalAlertQueue.Count); // Critical assessment already ran.
            Assert.Contains(stream.SensorTimeline.Values.SelectMany(packets => packets), p => p.FloatValue == 12);

            telemetry.Ingest(new TelemetryReadingRequest(sensorId, "moisture", FloatValue: 11));
            Assert.Single(stream.Snapshot().Alerts);

            telemetry.Ingest(new TelemetryReadingRequest(sensorId, "moisture", FloatValue: 65));
            Assert.Empty(stream.Snapshot().Alerts);
        }
        finally
        {
            string tempRoot = Path.GetFullPath(Path.GetTempPath());
            if (storage.FullName.StartsWith(tempRoot, StringComparison.OrdinalIgnoreCase)) storage.Delete(true);
        }
    }

    [Fact]
    public void OlderNormalPacketCannotClearNewerPriorityAlert()
    {
        DirectoryInfo storage = Directory.CreateTempSubdirectory("smartx-priority-order-");
        try
        {
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(
                new Dictionary<string, string?> { ["Storage:Path"] = storage.FullName }).Build();
            var registry = new SensorRegistry();
            var telemetry = new TelemetryService(registry, new IssueService());
            using var stream = new CommandStreamService(registry, telemetry, configuration);
            Guid sensorId = Guid.Parse("00000000-0000-0000-0000-000000000001");

            telemetry.Ingest(new TelemetryReadingRequest(sensorId, "moisture", FloatValue: 65));
            telemetry.Ingest(new TelemetryReadingRequest(sensorId, "moisture", FloatValue: 12));
            CommandStreamSnapshot snapshot = stream.Snapshot();

            Assert.Single(snapshot.Alerts);
            Assert.Contains(snapshot.Readings, reading => reading.Reading.FloatValue == 65);
            Assert.Contains(snapshot.Readings, reading => reading.Reading.FloatValue == 12);
        }
        finally
        {
            string tempRoot = Path.GetFullPath(Path.GetTempPath());
            if (storage.FullName.StartsWith(tempRoot, StringComparison.OrdinalIgnoreCase)) storage.Delete(true);
        }
    }

    [Fact]
    public void CategorySearchIsRecordedAsFilterHistory()
    {
        DirectoryInfo storage = Directory.CreateTempSubdirectory("smartx-filter-search-");
        try
        {
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(
                new Dictionary<string, string?> { ["Storage:Path"] = storage.FullName }).Build();
            var registry = new SensorRegistry();
            var telemetry = new TelemetryService(registry, new IssueService());
            using var stream = new CommandStreamService(registry, telemetry, configuration);

            stream.RecordSearch("", "Actuator", "all");
            CommandStreamSnapshot snapshot = stream.Snapshot(category: "Actuator");

            Assert.Equal(1, snapshot.RecordedSearches);
            Assert.True(Assert.Single(snapshot.RecentSearches).IsFilterOnly);
            Assert.Equal(3, snapshot.Devices.Length);
            Assert.Empty(snapshot.LearnedPatterns);
        }
        finally
        {
            string tempRoot = Path.GetFullPath(Path.GetTempPath());
            if (storage.FullName.StartsWith(tempRoot, StringComparison.OrdinalIgnoreCase)) storage.Delete(true);
        }
    }

    [Fact]
    public void FilteredSnapshotStillReportsEveryActuatorControlState()
    {
        DirectoryInfo storage = Directory.CreateTempSubdirectory("smartx-filter-controls-");
        try
        {
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(
                new Dictionary<string, string?> { ["Storage:Path"] = storage.FullName }).Build();
            var registry = new SensorRegistry();
            var telemetry = new TelemetryService(registry, new IssueService());
            using var stream = new CommandStreamService(registry, telemetry, configuration);
            Guid actuator = Guid.Parse("00000000-0000-0000-0000-000000000003");

            stream.Issue(new(actuator, "activate"));
            CommandStreamSnapshot snapshot = stream.Snapshot(category: "Power");

            Assert.DoesNotContain(snapshot.Devices, device => device.Id == actuator);
            Assert.Contains(snapshot.CommandTargets, device => device.Id == actuator);
            Assert.True(snapshot.ControlStates[actuator]);
        }
        finally
        {
            string tempRoot = Path.GetFullPath(Path.GetTempPath());
            if (storage.FullName.StartsWith(tempRoot, StringComparison.OrdinalIgnoreCase)) storage.Delete(true);
        }
    }

    [Fact]
    public async Task TimedOverrideReturnsToPreviousStateAndLeavesAuditableHistory()
    {
        DirectoryInfo storage = Directory.CreateTempSubdirectory("smartx-override-test-");
        try
        {
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(
                new Dictionary<string, string?> { ["Storage:Path"] = storage.FullName }).Build();
            var registry = new SensorRegistry();
            var telemetry = new TelemetryService(registry, new IssueService());
            using var stream = new CommandStreamService(registry, telemetry, configuration);
            Guid actuator = Guid.Parse("00000000-0000-0000-0000-000000000003");

            DeviceCommand issued = stream.Issue(new(actuator, "activate", "Moisture dropped", 1));
            Assert.Single(stream.Snapshot().ActiveOverrides);
            Assert.True(stream.Snapshot().ControlStates[actuator]);
            Assert.Throws<ArgumentException>(() => stream.Issue(new(actuator, "deactivate")));

            await Task.Delay(1100);
            CommandStreamSnapshot after = stream.Snapshot();
            Assert.Empty(after.ActiveOverrides);
            Assert.False(after.ControlStates[actuator]);
            Assert.False(after.CanUndo);
            Assert.Contains(after.Commands, c => c.IsAutomatic && c.IsUndo && c.UndoesCommandId == issued.Id);
        }
        finally
        {
            string tempRoot = Path.GetFullPath(Path.GetTempPath());
            if (storage.FullName.StartsWith(tempRoot, StringComparison.OrdinalIgnoreCase)) storage.Delete(true);
        }
    }

    [Fact]
    public void OperatorCanRevertTimedOverrideBeforeExpiry()
    {
        DirectoryInfo storage = Directory.CreateTempSubdirectory("smartx-revert-test-");
        try
        {
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(
                new Dictionary<string, string?> { ["Storage:Path"] = storage.FullName }).Build();
            var registry = new SensorRegistry();
            var telemetry = new TelemetryService(registry, new IssueService());
            using var stream = new CommandStreamService(registry, telemetry, configuration);
            Guid actuator = Guid.Parse("00000000-0000-0000-0000-000000000003");

            DeviceCommand issued = stream.Issue(new(actuator, "activate", "Test", 30));
            telemetry.Simulate(DateTimeOffset.UtcNow.AddSeconds(1));
            Assert.True(telemetry.GetRecentPackets().Last(p => p.SensorId == actuator).BoolValue);
            DeviceCommand reverted = stream.RevertTimedOverride(actuator);
            telemetry.Simulate(DateTimeOffset.UtcNow.AddSeconds(2));

            Assert.Equal(issued.Id, reverted.UndoesCommandId);
            Assert.Empty(stream.Snapshot().ActiveOverrides);
            Assert.False(stream.Snapshot().ControlStates[actuator]);
            Assert.False(telemetry.GetRecentPackets().Last(p => p.SensorId == actuator).BoolValue);
            Assert.False(stream.Snapshot().CanUndo);
        }
        finally
        {
            string tempRoot = Path.GetFullPath(Path.GetTempPath());
            if (storage.FullName.StartsWith(tempRoot, StringComparison.OrdinalIgnoreCase)) storage.Delete(true);
        }
    }
}
