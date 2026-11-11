using System.Text.Json;
using Microsoft.Extensions.Configuration;
using SmartX.Contracts;
using SmartX.Services;
using Xunit;

namespace SmartX.Tests;

public sealed class DeploymentLocationTests
{
    [Theory]
    [InlineData("Hydroponics - Zone 03")]
    [InlineData("Hydroponics \u00B7 Zone 03")]
    public void NewAndPreviouslySavedSeparatorsNormalizeToHyphens(string location)
    {
        Assert.Equal("Hydroponics - Zone 03", DeploymentLocation.Normalize(location));
    }

    [Fact]
    public void HyphensInsideLocationNamesRemainPartOfTheName()
    {
        Assert.Equal(["Hydroponics", "Sub-zone 1"],
            DeploymentLocation.Parse("Smart-X Campus - Hydroponics - Sub-zone 1"));
    }

    [Fact]
    public void RegistryMigratesPreviouslySavedLocations()
    {
        DirectoryInfo storage = Directory.CreateTempSubdirectory("smartx-location-test-");
        try
        {
            SensorDevice[] sensors = new SensorRegistry().GetSensors();
            sensors[0] = sensors[0] with { Location = "Hydroponics \u00B7 Zone 01" };
            string path = Path.Combine(storage.FullName, "sensors.json");
            File.WriteAllText(path, JsonSerializer.Serialize(sensors));
            IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(
                new Dictionary<string, string?> { ["Storage:Path"] = storage.FullName }).Build();

            var registry = new SensorRegistry(configuration);

            Assert.Equal("Hydroponics - Zone 01", registry.GetSensors()[0].Location);
            Assert.True(File.Exists(path + ".before-hyphen-locations.json"));
            Assert.Contains("Hydroponics - Zone 01", File.ReadAllText(path));
        }
        finally
        {
            storage.Delete(true);
        }
    }
}
