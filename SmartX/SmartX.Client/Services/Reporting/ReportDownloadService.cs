using Microsoft.JSInterop;
using SmartX.Client.Models;

namespace SmartX.Client.Services.Reporting;

public sealed class ReportDownloadService(IJSRuntime javascript) : IAsyncDisposable
{
    private IJSObjectReference? _module;

    public async Task DownloadAsync(GatewayReportData data)
    {
        byte[] pdf = GatewayReportPdf.Create(data);
        using var stream = new MemoryStream(pdf);
        using var reference = new DotNetStreamReference(stream);
        _module ??= await javascript.InvokeAsync<IJSObjectReference>("import", "./js/report-download.js");
        await _module.InvokeVoidAsync("downloadPdf", $"SmartX-report-{data.GeneratedAt:yyyyMMdd-HHmmss}.pdf", reference);
    }

    public async ValueTask DisposeAsync()
    {
        if (_module is not null) await _module.DisposeAsync();
    }
}
