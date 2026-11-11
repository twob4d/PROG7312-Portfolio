namespace SmartX.Contracts;

public record CreateSensorRequest(
    string Name,
    string MacAddress,
    string Location,
    string Category);
