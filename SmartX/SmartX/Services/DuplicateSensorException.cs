namespace SmartX.Services;

public sealed class DuplicateSensorException() : Exception("A sensor with this MAC address is already registered.");
