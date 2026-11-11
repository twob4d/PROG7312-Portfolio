using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using SmartX.Client.Models;
using SmartX.Client.Services;
using SmartX.Contracts;

namespace SmartX.Client.Components.Workspace;

public partial class GatewayWorkspace
{
    [Inject] private GatewayApi Api { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;
    [Parameter] public EventCallback ChangePillar { get; set; }
    [Parameter] public EventCallback SignedOut { get; set; }
    [Parameter] public WorkspaceView InitialView { get; set; }
    private readonly CancellationTokenSource _cancellation = new();
    private List<SensorDevice> Sensors = [];
    private readonly RadarSimulation Radar = new();
    private DashboardSnapshot? Snapshot;
    private DeploymentNode? Topology;
    private WorkspaceView CurrentView;
    private DateTime LastSync = DateTime.Now;
    private string Notice = "";
    private long NoticeVersion;
    private bool RegistrationOpen;
    private bool ScrollRequested;
    private Task? _refreshLoop;
    private bool ReadOnly => Api.Session.User?.IsGuest == true;
    private List<SensorDevice> ObservedSensors => Sensors;
    private DashboardSnapshot DisplaySnapshot => Snapshot!;

    private void ApplySnapshot(DashboardSnapshot snapshot)
    {
        Snapshot = snapshot;
        Sensors = snapshot.Devices.ToList();
        Radar.SetSensors(Sensors, snapshot.ConnectionEvents);
        LastSync = DateTime.Now;
    }

    protected override async Task OnInitializedAsync()
    {
        CurrentView = InitialView;
        await RefreshDataAsync();
        _refreshLoop = RefreshPeriodicallyAsync();
    }

    private async Task RefreshDataAsync()
    {
        try
        {
            ApplySnapshot(await Api.GetAsync<DashboardSnapshot>("api/dashboard"));
            await RefreshTopologyAsync();
            LastSync = DateTime.Now;
            Notice = "";
        }
        catch (GatewayApiException exception) { ShowNotice(exception.Message); }
    }

    private async Task RefreshTopologyAsync() => Topology = (await Api.GetAsync<TopologyResponse>("api/topology")).Root;

    private async Task RefreshPeriodicallyAsync()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        try
        {
            while (await timer.WaitForNextTickAsync(_cancellation.Token))
            {
                if (Api.Session.User is null) break;
                try
                {
                    DashboardSnapshot snapshot = await Api.GetAsync<DashboardSnapshot>("api/dashboard");
                    if (_cancellation.IsCancellationRequested) break;
                    ApplySnapshot(snapshot);
                }
                catch (GatewayApiException exception) { ShowNotice(exception.Message); }
                await InvokeAsync(StateHasChanged);
            }
        }
        catch (OperationCanceledException) { }
    }

    private void OpenRegistration()
    {
        if (!ReadOnly) RegistrationOpen = true;
    }

    private async Task DeviceRegistered()
    {
        RegistrationOpen = false;
        await RefreshDataAsync();
        await ShowView(WorkspaceView.Sensors);
        ShowNotice("Device registered and publishing to the mesh.");
    }

    private void ShowNotice(string message)
    {
        Notice = message;
        NoticeVersion++;
    }

    private void DismissNotice() => Notice = "";
    private void RadarDetectionsChanged() => StateHasChanged();

    private async Task ShowView(WorkspaceView view)
    {
        CurrentView = view;
        ScrollRequested = true;
        if (view == WorkspaceView.Deployment)
        {
            try { await RefreshTopologyAsync(); }
            catch (GatewayApiException exception) { ShowNotice(exception.Message); }
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!ScrollRequested) return;
        ScrollRequested = false;
        await JS.InvokeVoidAsync("window.scrollTo", 0, 0);
    }

    public async ValueTask DisposeAsync()
    {
        _cancellation.Cancel();
        if (_refreshLoop is not null) await _refreshLoop;
        _cancellation.Dispose();
    }
}
