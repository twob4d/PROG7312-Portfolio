using System.Reflection;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.OpenApi;
using SmartX.Contracts;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace SmartX.OpenApi;

public sealed class GatewayOperationFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        string action = context.MethodInfo.DeclaringType?.Name + "." + context.MethodInfo.Name;
        var definition = action switch
        {
            "AuthenticationController.Session" => new Endpoint("Authentication", "Get session and CSRF token", typeof(GatewaySession), "200", "Returns the current user (null when signed out), enabled login methods and a fresh CSRF token. Retain the response cookies."),
            "AuthenticationController.Login" => new Endpoint("Authentication", "Sign in to the gateway", typeof(GatewayUser), "200", "Exchanges Firebase credentials, a verified Google ID token, a gateway API key or guest access for a session cookie. Method names are case-sensitive. Google tokens must be obtained through the application's Google sign-in flow; Swagger does not open a Google popup."),
            "AuthenticationController.Register" => new Endpoint("Authentication", "Create a Firebase operator account", typeof(GatewayUser), "200", "Creates a REAL Firebase account and signs in. Requires configured Firebase, email and password. This is not device registration."),
            "AuthenticationController.Reset" => new Endpoint("Authentication", "Request a password reset email", typeof(GatewayError), "200", "Sends a REAL password-reset request through configured Firebase. Supply email only. The generic response does not reveal whether the account exists."),
            "AuthenticationController.Logout" => new Endpoint("Authentication", "Sign out and revoke the session", null, "204", "Revokes the server ticket and clears the browser session. Copied cookies can no longer be used."),
            "SensorsController.Get" => new Endpoint("Sensors", "List registered sensors", typeof(SensorDevice[]), "200", "Operators see the persisted registry. Guests see an independent five-device demonstration registry."),
            "SensorsController.Register" => new Endpoint("Sensors", "Register and validate a sensor placement", typeof(SensorDevice), "201", "Creates a sensor only after checking shared field rules, unique MAC and the complete proposed hierarchy. Location segments use ' - ' within Smart-X Campus, e.g. Hydroponics - Zone 03. The first segment is a zone and later segments are sub-zones; valid new branches are created automatically. An optional Smart-X Campus prefix is removed. Empty/repeated segments and device/location name conflicts are rejected before saving. Names must be unique within their parent, but may repeat in different locations."),
            "TelemetryController.Get" => new Endpoint("Telemetry", "Get historical jagged batches", typeof(JaggedBatchSnapshot), "200", "Returns all 24 unequal seeded batches flattened into the custom typed collection (12,252 packets). This is historical demonstration data, not the latest submissions; use the dashboard for those."),
            "TelemetryController.Ingest" => new Endpoint("Telemetry", "Submit a strongly typed sensor reading", typeof(DeviceTelemetry), "200", "Use a registered sensor ID and exactly ONE non-null value field. Environment: moisture float 0–100 or temperature float -80–150; Power: power integer 0–100000; Actuator: valve boolean; Security: motion boolean. The server validates the category and records the arrival time. Maximum request size: 16,384 bytes."),
            "DashboardController.Get" => new Endpoint("Dashboard", "Get live dashboard snapshot", typeof(DashboardSnapshot), "200", "Returns recorded telemetry, per-device latest readings, aggregates, issues and compact batch previews. Guest data is isolated. GET does not generate packets. Browser-only simulated radar detections and PDF export are frontend features, not separate API routes."),
            "DeploymentController.Get" => new Endpoint("Deployment", "Build and recursively validate the current deployment", typeof(TopologyResponse), "200", "Builds the hierarchy from the caller's sensor registry on every request, then recursively checks parent-child relationships, duplicate siblings, cycles and traversal limits. Device nodes carry the registered sensorId. Reading leaves describe each device's sensor channel. maxDepth is zero-based (4 means five levels). Guests see only their seeded tree. Returns 409 if existing saved locations cannot form a tree."),
            "CommandStreamController.Get" => new Endpoint("Command stream", "Get live devices, history and automated insights", typeof(CommandStreamSnapshot), "200", "Returns the live sorted reading timeline, active alerts, command history, search insights, learned response patterns and suggested actions. Filter by device query, category or alert state. Guests see an isolated read-only demonstration."),
            "CommandStreamController.Search" => new Endpoint("Command stream", "Record a device search or filter", typeof(CommandStreamSnapshot), "200", "Records an operator's query and matched device IDs, then returns the updated stream. Focused searches made during fault incidents contribute to response patterns; broad category and alert filters are recorded but do not train a specific device pattern."),
            "CommandStreamController.Command" => new Endpoint("Command stream", "Issue a simulated actuator override", typeof(DeviceCommand), "200", "Activate or deactivate an online actuator in the simulated gateway. Optional durationSeconds (1–3600) returns it to its previous state automatically. Commands and their reasons are recorded. No physical hardware is controlled."),
            "CommandStreamController.Undo" => new Endpoint("Command stream", "Undo the latest manual command", typeof(DeviceCommand), "200", "Restores the prior simulated actuator state using the command stack. Returns 400 if there is nothing to undo."),
            "CommandStreamController.RevertOverride" => new Endpoint("Command stream", "End a timed override early", typeof(DeviceCommand), "200", "Restores the simulated actuator state saved before its timed override. Returns 400 if no timed override is active for this device."),
            "SensorAttachmentsController.List" => new Endpoint("Attachments", "List a sensor's saved attachments", typeof(SensorAttachment[]), "200", "Lists encrypted-file metadata for the specified registered sensor. Operator access only."),
            "SensorAttachmentsController.Upload" => new Endpoint("Attachments", "Stream and encrypt a sensor attachment", typeof(SensorAttachment), "200", "Upload one file using the file picker below. File size: 1–5,000,000 bytes; whole multipart request limit: 5,100,000 bytes. Content and metadata are encrypted at rest and linked to sensorId. The API streams directly without plaintext form buffering. Swagger adds the required CSRF header before sending."),
            "SensorAttachmentsController.Download" => new Endpoint("Attachments", "Download and decrypt an attachment", null, "200", "Use a fileId from the upload or list response. The API verifies the encrypted content before returning the original bytes with Content-Disposition: attachment. Operator access only."),
            "IssuesController.Create" => new Endpoint("Issues", "Report a gateway issue", typeof(GatewayIssue), "201", "Requires a non-empty title. Returns the issue stored in the in-memory issue collection; retrieve current issues through the dashboard. Issues reset on server restart."),
            _ when context.ApiDescription.RelativePath == "api/health" => new Endpoint("Health", "Check gateway availability", null, "200", "Anonymous liveness check. Does not check Firebase connectivity or imply readiness of every integration."),
            _ => null
        };
        if (definition is null) return;
        operation.Summary = definition.Summary;
        operation.Description = definition.Description;
        operation.OperationId = definition.Tag + "_" + (context.ApiDescription.RelativePath == "api/health" ? "Check" : context.MethodInfo.Name);
        operation.Tags = new HashSet<OpenApiTagReference> { new(definition.Tag) };
        operation.Responses = new OpenApiResponses
        {
            [definition.Status] = Response(definition.Status == "201" ? "Created" : definition.Status == "204" ? "Signed out (no content)" : "Success", definition.Response)
        };
        var policies = context.MethodInfo.GetCustomAttributes<AuthorizeAttribute>()
            .Concat(context.MethodInfo.DeclaringType?.GetCustomAttributes<AuthorizeAttribute>() ?? []);
        if (policies.Any())
        {
            operation.Security = [new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("CookieSession")] = [] }];
            operation.Responses["401"] = Response("No valid session; sign in first (no response body)");
            if (policies.Any(policy => policy.Policy == "Operator"))
            {
                operation.Description += " **Operator session required; guests receive 403.**";
                operation.Responses["403"] = Response("Guest session is read-only (no response body)");
            }
        }
        if (context.ApiDescription.HttpMethod == "POST")
        {
            operation.Parameters ??= [];
            operation.Parameters.Add(new OpenApiParameter
            {
                Name = "X-CSRF-TOKEN", In = ParameterLocation.Header, Required = true,
                Description = "Required on the wire. Leave the default in Swagger UI: it is replaced automatically with a fresh token. Other clients must use csrfToken from GET /api/auth/session with the same cookies.",
                Schema = new OpenApiSchema { Type = JsonSchemaType.String, Default = JsonValue.Create("automatically supplied by Swagger UI") }
            });
            operation.Responses["400"] = new OpenApiResponse
            {
                Description = "Invalid fields, malformed JSON/multipart data, conflicting deployment placement, or missing/expired CSRF token.",
                Content = new Dictionary<string, OpenApiMediaType>
                {
                    ["application/json"] = new() { Schema = Schema(typeof(GatewayError)) },
                    ["application/problem+json"] = new() { Schema = Schema(typeof(ValidationProblemDetails)) }
                }
            };
            if (action != "AuthenticationController.Logout" && action != "SensorAttachmentsController.Upload")
                operation.Responses["415"] = Response("Unsupported request content type; use application/json");
        }
        if (action is "AuthenticationController.Login" or "AuthenticationController.Register" or "AuthenticationController.Reset")
        {
            operation.Responses["429"] = Response("Sign-in rate limit: 10 requests per minute per IP; retry after the window ends");
            operation.Responses["503"] = Response("Firebase is unconfigured or unavailable", typeof(GatewayError));
        }
        if (action == "AuthenticationController.Login")
        {
            operation.Security = [new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("ApiKeyLogin")] = [] }, new OpenApiSecurityRequirement()];
            operation.Responses["401"] = Response("Credentials or login method not accepted", typeof(GatewayError));
            Examples(("API key in JSON", """{"method":"api-key","apiKey":"YOUR_API_KEY"}"""),
                ("API key via Authorize bearer header", """{"method":"api-key"}"""),
                ("Read-only guest", """{"method":"guest"}"""),
                ("Firebase email and password", """{"method":"firebase","email":"operator@example.com","password":"YOUR_PASSWORD"}"""),
                ("Google ID token", """{"method":"google","idToken":"YOUR_GOOGLE_ID_TOKEN"}"""));
        }
        if (action == "AuthenticationController.Register") Examples(("Firebase account", """{"email":"operator@example.com","password":"YOUR_PASSWORD"}"""));
        if (action == "AuthenticationController.Reset") Examples(("Reset email", """{"email":"operator@example.com"}"""));
        if (action == "SensorsController.Register")
        {
            operation.Responses["409"] = Response("MAC address is already registered", typeof(GatewayError));
            Examples(("Sensor in a new sub-zone", """{"name":"Greenhouse Probe","macAddress":"02:10:20:30:40:50","location":"Hydroponics - Zone 03","category":"Environment"}"""));
        }
        if (action == "DeploymentController.Get") operation.Responses["409"] = Response("Saved deployment locations need attention", typeof(GatewayError));
        if (action == "TelemetryController.Ingest")
        {
            operation.Responses["413"] = Response("Request exceeds 16,384 bytes");
            Examples(("Moisture float", """{"sensorId":"00000000-0000-0000-0000-000000000001","metric":"moisture","floatValue":42.5}"""),
                ("Temperature float", """{"sensorId":"00000000-0000-0000-0000-000000000004","metric":"temperature","floatValue":7.1}"""),
                ("Power integer", """{"sensorId":"00000000-0000-0000-0000-000000000002","metric":"power","intValue":650}"""),
                ("Valve boolean", """{"sensorId":"00000000-0000-0000-0000-000000000003","metric":"valve","boolValue":true}"""),
                ("Motion boolean (replace with a registered Security sensor ID)", """{"sensorId":"11111111-1111-1111-1111-111111111111","metric":"motion","boolValue":false}"""));
        }
        if (action == "IssuesController.Create") Examples(("Operator observation", """{"title":"Reservoir Alpha needs a probe inspection"}"""));
        if (action == "CommandStreamController.Search") Examples(("Focused device search", """{"query":"Pump A","category":"Actuator","alert":"all"}"""),
            ("Category filter", """{"query":"","category":"Environment","alert":"active"}"""));
        if (action == "CommandStreamController.Command") Examples(("Timed activation", """{"deviceId":"00000000-0000-0000-0000-000000000003","action":"activate","reason":"Reservoir Alpha needs water","durationSeconds":120}"""));
        if (definition.Tag == "Attachments") operation.Responses["404"] = Response("Sensor or attachment not found", typeof(GatewayError));
        if (action == "SensorAttachmentsController.Upload")
        {
            operation.Responses["413"] = Response("Multipart request exceeds 5,100,000 bytes");
            operation.RequestBody = new OpenApiRequestBody
            {
                Required = true,
                Content = new Dictionary<string, OpenApiMediaType>
                {
                    ["multipart/form-data"] = new()
                    {
                        Schema = new OpenApiSchema
                        {
                            Type = JsonSchemaType.Object, Required = new HashSet<string> { "file" },
                            Properties = new Dictionary<string, IOpenApiSchema> { ["file"] = new OpenApiSchema { Type = JsonSchemaType.String, Format = "binary", Description = "One configuration, photo or log file (1–5,000,000 bytes)." } }
                        }
                    }
                }
            };
        }
        if (action == "SensorAttachmentsController.Download")
        {
            operation.Responses["200"] = new OpenApiResponse
            {
                Description = "Original decrypted file bytes",
                Content = new Dictionary<string, OpenApiMediaType> { ["application/octet-stream"] = new() { Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "binary" } } },
                Headers = new Dictionary<string, IOpenApiHeader> { ["Content-Disposition"] = new OpenApiHeader { Description = "attachment; filename*=UTF-8'' followed by the encoded original filename", Schema = new OpenApiSchema { Type = JsonSchemaType.String } } }
            };
        }
        if (definition.Tag == "Health") operation.Responses["200"] = new OpenApiResponse
        {
            Description = "Gateway process is responding", Content = new Dictionary<string, OpenApiMediaType>
            {
                ["application/json"] = new() { Schema = new OpenApiSchema { Type = JsonSchemaType.Object, Properties = new Dictionary<string, IOpenApiSchema> { ["status"] = new OpenApiSchema { Type = JsonSchemaType.String }, ["gateway"] = new OpenApiSchema { Type = JsonSchemaType.String } } }, Example = JsonNode.Parse("""{"status":"operational","gateway":"SXM-GW-01"}""") }
            }
        };

        IOpenApiSchema Schema(Type type) => context.SchemaGenerator.GenerateSchema(type, context.SchemaRepository);
        OpenApiResponse Response(string description, Type? type = null) => new()
        {
            Description = description,
            Content = type is null ? null : new Dictionary<string, OpenApiMediaType> { ["application/json"] = new() { Schema = Schema(type) } }
        };
        void Examples(params (string Name, string Json)[] examples)
        {
            if (operation.RequestBody?.Content is null) return;
            foreach (var media in operation.RequestBody.Content.Values)
                media.Examples = examples.ToDictionary(example => example.Name, example => (IOpenApiExample)new OpenApiExample { Summary = example.Name, Value = JsonNode.Parse(example.Json) });
        }
    }

    private sealed record Endpoint(string Tag, string Summary, Type? Response, string Status, string Description);
}
