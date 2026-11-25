var builder = DistributedApplication.CreateBuilder(args);

var postgres = builder.AddPostgres("postgres");
var database = postgres.AddDatabase("appdb");

var mailpit = builder.AddContainer("mailpit", "axllent/mailpit", "v1.34.0")
    .WithHttpEndpoint(targetPort: 8025, name: "ui")
    .WithEndpoint(targetPort: 1025, name: "smtp", scheme: "tcp")
    .WithHttpHealthCheck("/readyz", endpointName: "ui");

builder.AddDotnetProject("api", "../Api/Api.csproj")
    .WithReference(database).WaitFor(database)
    .WaitFor(mailpit)
    .WithEnvironment("Smtp__Endpoint", mailpit.GetEndpoint("smtp"))
    .WithHttpHealthCheck("/health", endpointName: "https");

builder.Build().Run();
