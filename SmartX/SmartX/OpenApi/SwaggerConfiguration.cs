using Microsoft.OpenApi;

namespace SmartX.OpenApi;

public static class SwaggerConfiguration
{
    public static void AddGatewaySwagger(this IServiceCollection services)
    {
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo
            {
                Title = "Smart-X IoT Mesh API", Version = "v1",
            });
            options.AddSecurityDefinition("ApiKeyLogin", new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http, Scheme = "bearer",
                Description = "Configured gateway API key (not a JWT). Used only by POST /api/auth/login with method api-key. Leave the apiKey JSON field out when using this header."
            });
            options.AddSecurityDefinition("CookieSession", new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.ApiKey, In = ParameterLocation.Cookie, Name = "SmartX.Session",
                Description = "Created by POST /api/auth/login and sent automatically by this browser. Do not paste a cookie here: browser JavaScript cannot set an HTTP-only Cookie header. Sign in using the login operation or the normal app."
            });
            options.OperationFilter<GatewayOperationFilter>();
            options.SchemaFilter<GatewaySchemaFilter>();
        });
    }

    public static void UseGatewaySwagger(this WebApplication app)
    {
        app.UseSwagger();
        app.UseSwaggerUI(options =>
        {
            options.SwaggerEndpoint("/swagger/v1/swagger.json", "Smart-X API v1");
            options.DocumentTitle = "Smart-X API explorer";
            options.ConfigObject.ValidatorUrl = null;
            options.DisplayRequestDuration();
            options.UseRequestInterceptor("""
                function(request) {
                    return (async function() {
                    const target = new URL(request.url, window.location.href);
                    if (target.origin !== window.location.origin) {
                        throw new Error('Smart-X API requests must stay on this gateway.');
                    }
                    request.credentials = 'same-origin';
                    const method = (request.method || 'GET').toUpperCase();
                    if (target.pathname.startsWith('/api/') && !['GET', 'HEAD', 'OPTIONS'].includes(method)) {
                        const response = await fetch('/api/auth/session', { credentials: 'same-origin', cache: 'no-store' });
                        if (!response.ok) throw new Error('Could not refresh the gateway form session. Refresh this page and try again.');
                        const session = await response.json();
                        if (!session.csrfToken) throw new Error('The gateway did not supply a CSRF token.');
                        request.headers = request.headers || {};
                        request.headers['X-CSRF-TOKEN'] = session.csrfToken;
                    }
                    return request;
                    })();
                }
                """.ReplaceLineEndings(" "));
        });
    }
}
