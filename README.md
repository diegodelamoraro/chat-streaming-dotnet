# ChatStream

Chat con IA en streaming construido con **ASP.NET Core (.NET 10)**, **Microsoft.Extensions.AI**, **EF Core + PostgreSQL**, **React + TypeScript** y **.NET Aspire**.

> 🚧 En construcción. Especificaciones en [`openspec/changes/chat-streaming-dotnet`](../../openspec/changes/chat-streaming-dotnet/proposal.md).

## Estructura

```
src/
  ChatStream.AppHost/          # .NET Aspire: orquesta PostgreSQL, API y frontend
  ChatStream.ServiceDefaults/  # OpenTelemetry, health checks, resiliencia
  ChatStream.Api/              # API ASP.NET Core (Minimal APIs)
web/                           # Frontend React + TypeScript + Vite
tests/
  ChatStream.Api.Tests/        # xUnit: unitarios + integración (Testcontainers)
```

## Requisitos

- .NET SDK 10 (fijado en `global.json`)
- Aspire CLI: `dotnet tool install -g Aspire.Cli`
- Node.js 22 o superior
- Docker en ejecución (PostgreSQL local y tests de integración)

## Ejecutar en local

```bash
cd web && npm install && cd ..
dotnet run --project src/ChatStream.AppHost
```

Se abre el dashboard de Aspire con tres recursos: `postgres`, `api` y `web`.

## Tests

```bash
dotnet test
```

Los tests de integración levantan un PostgreSQL real con Testcontainers y usan un cliente de IA falso: no llaman a ningún proveedor real ni gastan tokens.

## Versiones de paquetes

Todas las versiones de NuGet se fijan en [`Directory.Packages.props`](Directory.Packages.props) (Central Package Management).
