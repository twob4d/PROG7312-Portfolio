using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using SmartX.Client.Models;
using SmartX.Client.Services;
using SmartX.Contracts;

namespace SmartX.Client.Components.Workspace;

public partial class FilesView
{
    [Inject] private GatewayApi Api { get; set; } = default!;
    [Parameter] public List<SensorDevice> Sensors { get; set; } = [];
    [Parameter] public bool ReadOnly { get; set; }
    private List<SensorAttachment> UploadedFiles = [];
    private Guid UploadSensorId;
    private string FileStatus = "TXT, JSON, CSV, PNG or PDF";

    protected override async Task OnParametersSetAsync()
    {
        if (UploadSensorId == Guid.Empty && Sensors.Count > 0)
        {
            UploadSensorId = Sensors[0].Id;
            await LoadFilesAsync();
        }
    }

    private async Task LoadFilesAsync()
    {
        if (ReadOnly || UploadSensorId == Guid.Empty) { UploadedFiles = []; return; }
        try { UploadedFiles = await Api.GetAsync<List<SensorAttachment>>($"api/sensors/{UploadSensorId}/files"); }
        catch (GatewayApiException exception) { FileStatus = exception.Message; }
    }

    private async Task HandleFileSelected(InputFileChangeEventArgs eventArgs)
    {
        if (ReadOnly) return;
        IBrowserFile file = eventArgs.File;
        if (file.Size > 5_000_000)
        {
            FileStatus = "Files must be smaller than 5 MB.";
            return;
        }

        try
        {
            using Stream stream = file.OpenReadStream(5_000_000);
            await Api.UploadAsync(UploadSensorId, stream, file.Name);
            if (Api.Session.User is null) return;
            await LoadFilesAsync();
            FileStatus = $"{file.Name} attached successfully.";

        }
        catch (GatewayApiException exception)
        {
            FileStatus = exception.Message;
        }
    }
}
