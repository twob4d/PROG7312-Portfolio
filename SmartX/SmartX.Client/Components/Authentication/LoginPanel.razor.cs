using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using SmartX.Client.Models;
using SmartX.Client.Services;
using SmartX.Contracts;

namespace SmartX.Client.Components.Authentication;

public partial class LoginPanel
{
    [Inject] private GatewayApi Api { get; set; } = default!;
    [Inject] private GoogleSignInService Google { get; set; } = default!;
    [Parameter] public EventCallback SignedIn { get; set; }
    [Parameter] public string InitialError { get; set; } = "";
    private AuthenticationMode Mode = AuthenticationMode.Firebase;
    private AccountAction Action = AccountAction.SignIn;
    private string Email = "";
    private string Password = "";
    private string ConfirmPassword = "";
    private string Endpoint = "";
    private string ApiKey = "";
    private string Error = "";
    private string Message = "";
    private bool Busy;

    private string SubmitLabel => Busy ? "Please wait…" : Action switch
    {
        AccountAction.Reset => "Send reset email",
        AccountAction.Register => "Register with Firebase",
        _ => "Sign in with Firebase"
    };

    protected override void OnInitialized()
    {
        Endpoint = Api.GatewayEndpoint;
        Error = InitialError;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender || !Api.Session.FirebaseEnabled) return;
        try { await Google.PrepareAsync(Api.Session.FirebaseConfiguration); }
        catch (JSException)
        {
            Error = "The Google sign-in library could not load. Email and password sign-in is still available.";
            StateHasChanged();
        }
    }

    private void SelectMode(AuthenticationMode mode)
    {
        Mode = mode;
        Action = AccountAction.SignIn;
        Password = ConfirmPassword = ApiKey = Error = Message = "";
    }

    private void SelectAction(AccountAction action)
    {
        SelectMode(AuthenticationMode.Firebase);
        Action = action;
    }

    private Task SubmitFirebase() => RunAsync(async () =>
    {
        if (Action == AccountAction.Reset)
        {
            await Api.ResetPasswordAsync(Email);
            Message = "If the account exists, a password reset email has been requested.";
            return;
        }
        if (Action == AccountAction.Register)
        {
            if (Password != ConfirmPassword) throw new GatewayApiException("The passwords do not match.");
            await Api.RegisterAsync(new FirebaseAccountRequest(Email, Password));
        }
        else
        {
            await Api.LoadSessionAsync();
            await Api.LoginAsync(new GatewayLoginRequest("firebase", Email, Password));
        }
        await CompleteSignIn();
    });

    private Task ConnectApi() => RunAsync(async () =>
    {
        Api.ValidateEndpoint(Endpoint);
        await Api.LoadSessionAsync();
        await Api.LoginAsync(new GatewayLoginRequest("api-key", ApiKey: ApiKey));
        await CompleteSignIn();
    });

    private Task EnterGuest() => RunAsync(async () =>
    {
        await Api.LoadSessionAsync();
        await Api.LoginAsync(new GatewayLoginRequest("guest"));
        await CompleteSignIn();
    });

    private Task SignInWithGoogle() => RunAsync(async () =>
    {
        string token = await Google.SignInAsync(Api.Session.FirebaseConfiguration);
        await Api.LoadSessionAsync();
        await Api.LoginAsync(new GatewayLoginRequest("google", IdToken: token));
        await CompleteSignIn();
    });

    private async Task CompleteSignIn()
    {
        Password = ConfirmPassword = ApiKey = "";
        await SignedIn.InvokeAsync();
    }

    private async Task RunAsync(Func<Task> action)
    {
        if (Busy) return;
        Busy = true;
        Error = Message = "";
        try { await action(); }
        catch (GatewayApiException exception) { Error = exception.Message; }
        finally { Busy = false; }
    }
}
