using Microsoft.AspNetCore.Components;
using SmartX.Client.Services;
using SmartX.Contracts;

namespace SmartX.Client.Components.Workspace;

public partial class DeploymentView
{
    [Inject] private GatewayApi Api { get; set; } = default!;
    [Parameter, EditorRequired] public DeploymentNode Topology { get; set; } = default!;
    private DeploymentValidation? Validation;
    private readonly List<DeploymentTraceStep> VisibleTrace = [];
    private readonly HashSet<string> ValidatedNodes = [];
    private readonly CancellationTokenSource _cancellation = new();
    private bool ValidationRunning;
    private string? CheckingNode;
    private string Error = "";
    private DeploymentNode DisplayedTopology = default!;
    private DeploymentNode? _lastTopology;
    private int _revision;

    protected override void OnParametersSet()
    {
        if (ReferenceEquals(_lastTopology, Topology)) return;
        _lastTopology = Topology;
        DisplayedTopology = Topology;
        _revision++;
        Validation = null;
        VisibleTrace.Clear();
        ValidatedNodes.Clear();
        CheckingNode = null;
        ValidationRunning = false;
        Error = "";
    }

    private async Task RunValidation()
    {
        if (ValidationRunning) return;
        ValidationRunning = true;
        int revision = ++_revision;
        Error = "";
        Validation = null;
        VisibleTrace.Clear();
        ValidatedNodes.Clear();
        try
        {
            TopologyResponse result = await Api.GetAsync<TopologyResponse>("api/topology");
            if (revision != _revision) return;
            DisplayedTopology = result.Root;
            Validation = result.Validation;
            foreach (DeploymentTraceStep step in Validation.Trace)
            {
                _cancellation.Token.ThrowIfCancellationRequested();
                if (revision != _revision) return;
                CheckingNode = step.Path;
                VisibleTrace.Add(step);
                StateHasChanged();
                await Task.Delay(80, _cancellation.Token);
                if (revision != _revision) return;
                if (step.Valid) ValidatedNodes.Add(step.Path);
            }
        }
        catch (GatewayApiException exception) { if (revision == _revision) Error = exception.Message; }
        catch (OperationCanceledException) { }
        finally { if (revision == _revision) { CheckingNode = null; ValidationRunning = false; } }
    }

    public void Dispose() { _revision++; _cancellation.Cancel(); _cancellation.Dispose(); }
}
