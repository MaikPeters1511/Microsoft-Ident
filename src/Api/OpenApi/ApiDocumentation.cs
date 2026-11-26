using App.Api.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.OpenApi;

namespace App.Api.OpenApi;

public static class ApiDocumentation
{
    private const string Session = "sessionCookie";

    public static IServiceCollection AddApiDocumentation(this IServiceCollection services) =>
        services.AddOpenApi(options =>
        {
            options.AddDocumentTransformer((document, _, _) =>
            {
                document.Components ??= new OpenApiComponents();
                document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
                document.Components.SecuritySchemes[Session] = new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.ApiKey, In = ParameterLocation.Cookie, Name = "__Host-session",
                    Description = "Sitzungscookie nach der Anmeldung.",
                };
                return Task.CompletedTask;
            });
            // Was aus dem Schutz eines Endpoints folgt, steht nur hier und nicht an jedem Endpoint.
            options.AddOperationTransformer((operation, context, _) =>
            {
                var metadata = context.Description.ActionDescriptor.EndpointMetadata;
                var anonymous = metadata.OfType<IAllowAnonymous>().Any();
                if (context.Description.HttpMethod is not "GET")
                {
                    Add(operation, "400", "Ungültige Eingabe oder fehlender Antiforgery-Nachweis.");
                    operation.Parameters ??= [];
                    operation.Parameters.Add(new OpenApiParameter
                    {
                        Name = "X-XSRF-TOKEN", In = ParameterLocation.Header, Required = true,
                        Description = "Wert des Cookies XSRF-TOKEN aus GET /api/auth/antiforgery.",
                        Schema = new OpenApiSchema { Type = JsonSchemaType.String },
                    });
                }
                if (metadata.OfType<EnableRateLimitingAttribute>().Any()) Add(operation, "429", "Zu viele Anfragen.");
                if (!anonymous)
                {
                    Add(operation, "401", "Keine gültige Sitzung.");
                    operation.Security ??= [];
                    operation.Security.Add(new OpenApiSecurityRequirement
                    {
                        [new OpenApiSecuritySchemeReference(Session, context.Document)] = [],
                    });
                }
                if (metadata.OfType<IAuthorizeData>().Any(a => a.Policy == AdminAccess.Policy))
                    Add(operation, "403", "Nur Administratoren mit starker, bei Änderungen frischer Anmeldung.");
                return Task.CompletedTask;
            });
        });

    private static void Add(OpenApiOperation operation, string status, string description)
    {
        operation.Responses ??= [];
        operation.Responses.TryAdd(status, new OpenApiResponse { Description = description });
    }
}
