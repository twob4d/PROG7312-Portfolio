using System.Text.Json.Nodes;
using Microsoft.OpenApi;
using SmartX.Contracts;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace SmartX.OpenApi;

public sealed class GatewaySchemaFilter : ISchemaFilter
{
    public void Apply(IOpenApiSchema model, SchemaFilterContext context)
    {
        if (model is not OpenApiSchema schema) return;
        if (context.Type == typeof(CreateSensorRequest))
        {
            schema.Required = new HashSet<string> { "name", "macAddress", "location", "category" };
            Field("name", "Device name; must not clash with a sibling device or sub-zone.", 80);
            Field("location", "1–12 location segments separated by ' - ', each 1–80 characters, within Smart-X Campus. Maximum 120 characters overall. Empty/repeated segments, slashes, control characters and arrows are rejected. Valid new zones/sub-zones are created automatically.", 120);
            if (Property("macAddress") is { } mac) { mac.Pattern = "^([0-9A-Fa-f]{2}:){5}[0-9A-Fa-f]{2}$"; mac.Description = "Unique colon-separated MAC address, compared without case sensitivity."; }
            Enum("category", "Environment", "Power", "Actuator", "Security");
        }
        if (context.Type == typeof(GatewayLoginRequest))
        {
            schema.Required = new HashSet<string> { "method" };
            Enum("method", "api-key", "guest", "firebase", "google");
            if (Property("password") is { } password) { password.Format = "password"; password.WriteOnly = true; }
            if (Property("apiKey") is { } key) key.WriteOnly = true;
            if (Property("idToken") is { } token) token.WriteOnly = true;
        }
        if (context.Type == typeof(FirebaseAccountRequest))
        {
            schema.Required = new HashSet<string> { "email" };
            if (Property("password") is { } password) { password.Format = "password"; password.WriteOnly = true; password.Description = "Required for account registration; omitted for password reset."; }
        }
        if (context.Type == typeof(TelemetryReadingRequest))
        {
            schema.Required = new HashSet<string> { "sensorId", "metric" };
            schema.Description = "Exactly one non-null typed value is required. Use the operation's named examples; supplying all three value fields is invalid. Category-specific metric and range validation is enforced on the server.";
            Enum("metric", "moisture", "temperature", "power", "valve", "pump", "relay", "motion");
        }
        if (context.Type == typeof(DeploymentNode) && Property("sensorId") is { } sensorId)
            sensorId.Description = "Registry identity on device nodes; null on facility/location/reading nodes.";
        if (context.Type == typeof(SensorDevice))
        {
            Enum("status", "online", "warning", "offline");
            if (Property("lastSeen") is { } lastSeen)
                lastSeen.Description = "Gateway time of the last accepted packet. Does not advance while a simulated device is offline.";
        }
        if (context.Type == typeof(DeviceConnectionEvent))
        {
            schema.Description = "Recorded gateway connection transition, retained independently of browser visits. Sequence is increasing within the current gateway process.";
            Enum("level", "healthy", "warning", "critical");
        }
        if (context.Type == typeof(DashboardSnapshot))
        {
            if (Property("devices") is { } devices) devices.Description = "Connection states captured with this dashboard snapshot; used by the client and radar.";
            if (Property("connectionEvents") is { } events) events.Description = "Most recent 128 gateway fault and recovery events, newest first. Radar presentation reveals new events at the next beam crossing.";
            if (Property("deviceReadings") is { } readings) readings.Description = "Last recorded readings including stale readings from offline devices. Aggregate power and moisture use connected devices only.";
        }

        OpenApiSchema? Property(string name) => schema.Properties is not null && schema.Properties.TryGetValue(name, out var property) ? property as OpenApiSchema : null;
        void Field(string name, string description, int maximum)
        {
            if (Property(name) is not { } field) return;
            field.Description = description; field.MinLength = 1; field.MaxLength = maximum;
        }
        void Enum(string name, params string[] values)
        {
            if (Property(name) is { } field) field.Enum = values.Select(value => (JsonNode)JsonValue.Create(value)!).ToList();
        }
    }
}
