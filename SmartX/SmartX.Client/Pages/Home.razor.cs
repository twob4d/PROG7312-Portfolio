using SmartX.Client.Services;
using SmartX.Client.Models;

namespace SmartX.Client.Pages;

public partial class Home
{
    private bool Initializing = true;
    private bool InWorkspace;
    private WorkspaceView InitialView;
    private string Error = "";

    protected override async Task OnInitializedAsync()
    {
        Api.SessionExpired += SessionExpired;
        try { await Api.LoadSessionAsync(); }
        catch (GatewayApiException exception) { Error = exception.Message; }
        finally { Initializing = false; }
    }

    private void OnSignedIn()
    {
        Error = "";
        InWorkspace = false;
    }

    private void EnterWorkspace(WorkspaceView view)
    {
        InitialView = view;
        InWorkspace = true;
    }

    private async Task SignOut()
    {
        try
        {
            await Api.LogoutAsync();
            InWorkspace = false;
            Error = "";
        }
        catch (GatewayApiException exception) { Error = exception.Message; }
    }

    private void SessionExpired()
    {
        InWorkspace = false;
        Error = "Your session ended. Sign in again to continue.";
        _ = InvokeAsync(StateHasChanged);
    }

    public void Dispose() => Api.SessionExpired -= SessionExpired;
}
