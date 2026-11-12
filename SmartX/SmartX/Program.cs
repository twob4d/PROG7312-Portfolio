using Microsoft.AspNetCore.DataProtection;
using SmartX.Authentication;
using SmartX.Services;
using SmartX.OpenApi;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Services.AddGatewaySwagger();
var dataProtection = builder.Services.AddDataProtection().PersistKeysToFileSystem(
    new DirectoryInfo(Path.Combine(builder.Environment.ContentRootPath, ".data-protection")));
if (OperatingSystem.IsWindows()) dataProtection.ProtectKeysWithDpapi();
builder.AddGatewayAuthentication();
builder.Services.AddControllers(options => options.Filters.Add<GatewayAntiforgeryFilter>());
builder.Services.AddSingleton<SensorRegistry>();
builder.Services.AddSingleton<IssueService>();
builder.Services.AddSingleton<TelemetryService>();
builder.Services.AddSingleton<CommandStreamService>();
builder.Services.AddHostedService(provider => provider.GetRequiredService<CommandStreamService>());
builder.Services.AddHostedService<TelemetrySimulationWorker>();
builder.Services.AddSingleton<DeploymentService>();
builder.Services.AddSingleton<DeploymentTreeBuilder>();
builder.Services.AddSingleton<DeploymentValidator>();
builder.Services.AddSingleton<SensorAttachmentService>();
builder.Services.AddSingleton<EncryptedAttachmentStore>();
builder.Services.AddSingleton<AttachmentProtectionKeys>();

var app = builder.Build();
#if !SEPARATE_FRONTEND
if (app.Environment.IsDevelopment()) app.UseWebAssemblyDebugging();
#endif
if (app.Environment.IsDevelopment())
{
    app.UseGatewaySwagger();
}

#if !SEPARATE_FRONTEND
app.UseBlazorFrameworkFiles();
app.UseStaticFiles();
#endif
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapControllers();
app.MapGet("/api/health", () => Results.Ok(new { status = "operational", gateway = "SXM-GW-01" }));
app.Map("/api/{**path}", () => Results.NotFound());
#if !SEPARATE_FRONTEND
app.MapFallbackToFile("index.html");
#endif
app.Run();
