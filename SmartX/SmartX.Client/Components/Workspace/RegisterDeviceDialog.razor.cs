using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;
using SmartX.Client.Models;
using SmartX.Client.Services;
using SmartX.Contracts;
using System.Text.RegularExpressions;

namespace SmartX.Client.Components.Workspace;

public partial class RegisterDeviceDialog : IAsyncDisposable
{
    private static readonly Regex MacAddressPattern = new("^([0-9A-Fa-f]{2}:){5}[0-9A-Fa-f]{2}$", RegexOptions.Compiled);
    private static readonly Regex ScannedMacPattern = new("(?<![0-9A-Fa-f])(?:[0-9A-Fa-f]{2}[:-]){5}[0-9A-Fa-f]{2}(?![0-9A-Fa-f])", RegexOptions.Compiled);
    private static readonly Regex CompactMacPattern = new("^[0-9A-Fa-f]{12}$", RegexOptions.Compiled);
    private static readonly string[] SensorCategories = ["Environment", "Power", "Actuator", "Security"];

    [Inject] private GatewayApi Api { get; set; } = default!;
    [Inject] private IJSRuntime JavaScript { get; set; } = default!;
    [Parameter] public EventCallback Closed { get; set; }
    [Parameter] public EventCallback Registered { get; set; }
    private SensorForm NewSensor = new();
    private string RegistrationError = "";
    private bool Saving;
    private bool Scanning;
    private bool ScanSucceeded;
    private IJSObjectReference? _scannerModule;

    private async Task RegisterSensor()
    {
        if (Saving) return;
        RegistrationError = "";
        NewSensor.Name = NewSensor.Name.Trim();
        NewSensor.MacAddress = NewSensor.MacAddress.Trim().ToUpperInvariant();
        NewSensor.Location = NewSensor.Location.Trim();
        if (string.IsNullOrWhiteSpace(NewSensor.Name) || string.IsNullOrWhiteSpace(NewSensor.Location))
        {
            RegistrationError = "Enter a device name and deployment location.";
            return;
        }
        if (!MacAddressPattern.IsMatch(NewSensor.MacAddress))
        {
            RegistrationError = "Enter a valid MAC address in the format 8A:4F:2C:91:07:DE.";
            return;
        }

        Saving = true;
        string? validation = SensorRegistrationRules.Validate(new CreateSensorRequest(NewSensor.Name, NewSensor.MacAddress, NewSensor.Location, NewSensor.Category));
        if (validation is not null) { Saving = false; RegistrationError = validation; return; }
        try
        {
            await Api.PostAsync("api/sensors", new CreateSensorRequest(
                NewSensor.Name, NewSensor.MacAddress, NewSensor.Location, NewSensor.Category));
            await Registered.InvokeAsync();
        }
        catch (GatewayApiException exception) { RegistrationError = exception.Message; }
        finally { Saving = false; }
    }

    private void GenerateRandomSensor()
    {
        byte[] address = new byte[6];
        Random.Shared.NextBytes(address);
        address[0] = (byte)((address[0] | 0x02) & 0xFE);
        NewSensor.Name = $"Edge sensor {Random.Shared.Next(10, 100)}";
        NewSensor.MacAddress = string.Join(":", address.Select(value => value.ToString("X2")));
        NewSensor.Location = $"Facility A - Zone {Random.Shared.Next(1, 4)} - Node {Random.Shared.Next(1, 10)}";
        NewSensor.Category = SensorCategories[Random.Shared.Next(SensorCategories.Length)];
        RegistrationError = "";
    }

    private async Task ScanDeviceId(InputFileChangeEventArgs args)
    {
        if (Scanning || args.File is null) return;
        Scanning = true;
        ScanSucceeded = false;
        RegistrationError = "";
        try
        {
            await using Stream stream = args.File.OpenReadStream(2 * 1024 * 1024);
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer);
            string dataUrl = $"data:{args.File.ContentType};base64,{Convert.ToBase64String(buffer.ToArray())}";
            _scannerModule ??= await JavaScript.InvokeAsync<IJSObjectReference>("import", "./js/device-scanner.js");
            string? rawValue = await _scannerModule.InvokeAsync<string?>("scanImage", dataUrl);
            string? macAddress = NormalizeScannedMac(rawValue);
            if (macAddress is null)
            {
                RegistrationError = string.IsNullOrWhiteSpace(rawValue)
                    ? "No barcode or QR code was detected. Try a clearer image or use Generate random sensor."
                    : "The scanned code did not contain a 12-digit device MAC address.";
                return;
            }

            NewSensor.MacAddress = macAddress;
            ScanSucceeded = true;
            RegistrationError = $"Device ID scanned: {macAddress}";
        }
        catch (JSException)
        {
            RegistrationError = "Barcode scanning is not supported by this browser. Enter the MAC address or use Generate random sensor.";
        }
        catch (IOException)
        {
            RegistrationError = "The scan image could not be read. Please try again with a smaller image.";
        }
        finally { Scanning = false; }
    }

    private static string? NormalizeScannedMac(string? rawValue)
    {
        if (string.IsNullOrWhiteSpace(rawValue)) return null;
        Match separated = ScannedMacPattern.Match(rawValue);
        if (separated.Success)
            return separated.Value.Replace('-', ':').ToUpperInvariant();

        string compact = rawValue.Trim();
        if (!CompactMacPattern.IsMatch(compact)) return null;
        return string.Join(":", Enumerable.Range(0, 6).Select(index => compact.Substring(index * 2, 2))).ToUpperInvariant();
    }

    public async ValueTask DisposeAsync()
    {
        if (_scannerModule is not null) await _scannerModule.DisposeAsync();
    }
}
