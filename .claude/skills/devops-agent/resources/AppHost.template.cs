// Aspire 17. Projektdatei: Sdk="Microsoft.NET.Sdk", OutputType Exe, net11.0,
// PackageReferences (17.0.0): Aspire.Hosting.AppHost, .Dotnet, .PostgreSQL, .Qdrant, .JavaScript.
var builder = DistributedApplication.CreateBuilder(args);

var postgres = builder.AddPostgres("postgres").WithDataVolume();
var database = postgres.AddDatabase("appdb");
var qdrant = builder.AddQdrant("qdrant").WithDataVolume();

var api = builder.AddDotnetProject("api", "../[Api]/[Api].csproj")
    .WithReference(database).WaitFor(database)
    .WithReference(qdrant).WaitFor(qdrant)
    .WithExternalHttpEndpoints();

// WebAuthn braucht HTTPS: Zertifikat im Angular-Dev-Server und festen Port konfigurieren.
builder.AddJavaScriptApp("web", "../[web]", "start")
    .WithReference(api).WaitFor(api)
    .WithHttpsEndpoint(port: 4200, env: "PORT", isProxied: false)
    .WithHttpHealthCheck("/", endpointName: "https");

builder.Build().Run();
