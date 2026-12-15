var builder = DistributedApplication.CreateBuilder(args);

// PostgreSQL con la extensión pgvector (se reutilizará en el proyecto 2 - RAG).
var postgres = builder.AddPostgres("postgres")
    .WithImage("pgvector/pgvector", "pg17")
    .WithDataVolume("chatstream-pgdata")
    .WithLifetime(ContainerLifetime.Persistent);

var database = postgres.AddDatabase("chatstream");

var api = builder.AddDotnetProject("api", "../ChatStream.Api/ChatStream.Api.csproj")
    .WithReference(database)
    .WaitFor(database)
    .WithExternalHttpEndpoints();

builder.AddViteApp("web", "../../web")
    .WithReference(api)
    .WaitFor(api)
    .WithExternalHttpEndpoints();

builder.Build().Run();
