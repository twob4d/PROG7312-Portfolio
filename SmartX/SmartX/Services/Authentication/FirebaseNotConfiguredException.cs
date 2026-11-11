namespace SmartX.Services.Authentication;

public sealed class FirebaseNotConfiguredException() : Exception(
    "Firebase setup is required. Add your Firebase web configuration to the API server settings.");
