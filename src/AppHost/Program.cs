var builder = DistributedApplication.CreateBuilder(args);

var postgres = builder.AddPostgres("postgres");
// Tests starten ohne Volume und damit mit leerer Datenbank.
if (!string.Equals(builder.Configuration["Persistence:UseVolume"], "false", StringComparison.OrdinalIgnoreCase))
    postgres.WithDataVolume("app-postgres-data");
var database = postgres.AddDatabase("appdb");

var mailpit = builder.AddContainer("mailpit", "axllent/mailpit", "v1.35.1")
    .WithHttpEndpoint(targetPort: 8025, name: "ui")
    .WithEndpoint(targetPort: 1025, name: "smtp", scheme: "tcp")
    .WithHttpHealthCheck("/readyz", endpointName: "ui");

var api = builder.AddDotnetProject("api", "../Api/Api.csproj")
    .WithReference(database).WaitFor(database)
    .WaitFor(mailpit)
    .WithEnvironment("Smtp__Endpoint", mailpit.GetEndpoint("smtp"))
    .WithEnvironment("App__PublicUrl", "https://localhost:4200")
    // Relying-Party-ID. Eine spätere Änderung macht vorhandene Passkeys unbrauchbar.
    .WithEnvironment("Passkeys__ServerDomain", "localhost")
    .WithHttpHealthCheck("/health", endpointName: "https");

// Aus User Secrets oder Environment Variable, nie fest im Repository.
if (builder.Configuration["Admin:InitialEmail"] is { } initialAdmin)
    api.WithEnvironment("Admin__InitialEmail", initialAdmin);
if (builder.Configuration["RateLimit:PermitLimit"] is { } permitLimit)
    api.WithEnvironment("RateLimit__PermitLimit", permitLimit);
if (builder.Configuration["Auth:SecurityStampInterval"] is { } stampInterval)
    api.WithEnvironment("Auth__SecurityStampInterval", stampInterval);
if (builder.Configuration["Deletion:Interval"] is { } deletionInterval)
    api.WithEnvironment("Deletion__Interval", deletionInterval);

// Eine Origin: Der Dev-Server leitet /api an die API weiter. Fester Port wegen WebAuthn.
builder.AddJavaScriptApp("web", "../web", "start")
    .WithReference(api).WaitFor(api)
    .WithHttpsEndpoint(port: 4200, env: "PORT", isProxied: false)
    .WithHttpHealthCheck("/", endpointName: "https");

builder.Build().Run();
