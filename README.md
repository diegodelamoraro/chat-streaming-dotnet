# ChatStream

[![CI](https://github.com/diegodelamoraro/chat-streaming-dotnet/actions/workflows/ci.yml/badge.svg)](https://github.com/diegodelamoraro/chat-streaming-dotnet/actions/workflows/ci.yml)

Chat con IA en streaming construido con **ASP.NET Core (.NET 10)**, **Microsoft.Extensions.AI**, **EF Core + PostgreSQL**, **React + TypeScript** y **.NET Aspire**.

> 🚧 En construcción. Especificaciones en [`openspec/changes/chat-streaming-dotnet`](openspec/changes/chat-streaming-dotnet/proposal.md).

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

> La API **no arranca** hasta que el modelo por defecto tenga sus credenciales (ver la sección siguiente). El error del dashboard indica qué proveedor falta configurar.

## Modelos de IA y credenciales

Los modelos se definen en la sección `Llm` de [`src/ChatStream.Api/appsettings.json`](src/ChatStream.Api/appsettings.json). Por defecto están habilitados **Claude Haiku 5.5** (modelo por defecto) y **Claude Opus 5.5**; Ollama viene deshabilitado.

### Guardar las claves (nunca en el repositorio)

En local, las claves van a [`dotnet user-secrets`](https://learn.microsoft.com/aspnet/core/security/app-secrets), que las guarda fuera del proyecto. Para Claude, crea una clave de API en la Claude Console y ejecuta:

```bash
dotnet user-secrets set "Llm:Providers:Claude:ApiKey" "<tu-clave>" --project src/ChatStream.Api
```

Otros proveedores:

```bash
dotnet user-secrets set "Llm:Providers:OpenAI:ApiKey" "<tu-clave>" --project src/ChatStream.Api
dotnet user-secrets set "Llm:Providers:AzureOpenAI:Endpoint" "https://<recurso>.openai.azure.com" --project src/ChatStream.Api
dotnet user-secrets set "Llm:Providers:AzureOpenAI:ApiKey" "<tu-clave>" --project src/ChatStream.Api
```

Para ver qué hay guardado: `dotnet user-secrets list --project src/ChatStream.Api`. En Azure, las claves viven en Key Vault.

Al arrancar, la API comprueba que cada proveedor con modelos habilitados tiene su clave o endpoint. Si falta algo, no arranca y el error nombra la clave que falta, sin mostrar valores.

### Añadir un modelo

Añade una entrada en `Llm:Models`. La clave es el id interno, que es el que se guarda en cada conversación:

```json
"gpt-mini": {
  "DisplayName": "GPT mini",
  "Provider": "OpenAI",
  "ProviderModelId": "<id del modelo en OpenAI>",
  "InputPricePerMillion": 0.15,
  "OutputPricePerMillion": 0.60
}
```

| Campo | Significado |
|---|---|
| `Provider` | `Claude`, `AzureOpenAI`, `OpenAI` u `Ollama` |
| `ProviderModelId` | Id del modelo en el proveedor (en Azure OpenAI, el nombre del *deployment*) |
| `InputPricePerMillion` / `OutputPricePerMillion` | Dólares por millón de tokens, para estimar el coste |
| `Enabled` | `false` lo oculta sin borrarlo (por defecto `true`) |

Reinicia la API: el modelo aparece en `GET /api/models` y en el selector, sin tocar código. Para cambiar el modelo por defecto, cambia `Llm:DefaultModelId`.

### Probar sin clave de pago: Ollama en local

1. Instala [Ollama](https://ollama.com) y descarga un modelo: `ollama pull llama3.2`
2. Habilítalo como modelo por defecto y deshabilita los de Claude (también con user-secrets, para no tocar `appsettings.json`):

```bash
dotnet user-secrets set "Llm:Models:local-ollama:Enabled" "true" --project src/ChatStream.Api
dotnet user-secrets set "Llm:DefaultModelId" "local-ollama" --project src/ChatStream.Api
dotnet user-secrets set "Llm:Models:claude-haiku:Enabled" "false" --project src/ChatStream.Api
dotnet user-secrets set "Llm:Models:claude-opus:Enabled" "false" --project src/ChatStream.Api
```

3. Arranca con `dotnet run --project src/ChatStream.AppHost`. Ollama escucha por defecto en `http://localhost:11434` (`Llm:Providers:Ollama:Endpoint`).

## Tests

```bash
dotnet test
```

Los tests de integración levantan un PostgreSQL real con Testcontainers y usan un cliente de IA falso: no llaman a ningún proveedor real ni gastan tokens.

Frontend (Vitest: cliente HTTP, parser SSE, hook `useChatStream` y saneado del Markdown):

```bash
cd web && npm test
```

## Frontend

React + TypeScript + Vite en [`web/`](web/), con TanStack Query para la API REST y un hook propio (`useChatStream`) que lee la respuesta SSE con `fetch` y la detiene con `AbortController`.

- **Desarrollo:** Aspire arranca Vite, que reenvía `/api` a la API (mismo origen, sin CORS).
- **Producción:** al compilar la API en `Release` se ejecuta `npm run build` y el resultado se copia a `src/ChatStream.Api/wwwroot` (ignorado por git). La API sirve esos archivos y devuelve `index.html` en cualquier ruta del cliente; las rutas `/api` nunca reciben HTML. Para omitir este paso (por ejemplo, si un Dockerfile compila el frontend en otra etapa): `-p:BuildFrontend=false`.

### Seguridad de la sesión

El token de acceso (15 minutos) solo vive en memoria; el de renovación se guarda en `localStorage` para mantener la sesión al recargar. Eso lo expone si alguna vez se ejecutara JavaScript ajeno en la página (XSS). Se mitiga así:

- las respuestas del modelo se muestran como Markdown **saneado** (sin HTML crudo ni enlaces `javascript:`);
- la API envía una **Content-Security-Policy** estricta (`script-src 'self'`, sin scripts en línea);
- los tokens de acceso son de vida corta.

Es un compromiso aceptable para un proyecto de portafolio; en un producto real el token de renovación iría en una cookie `HttpOnly`.

## Despliegue en Azure

La infraestructura se genera a partir del modelo de Aspire del AppHost con [Azure Developer CLI](https://learn.microsoft.com/azure/developer/azure-developer-cli/) ([`azure.yaml`](azure.yaml)):

| Recurso | Para qué |
|---|---|
| Azure Container Apps (+ Container Registry y Log Analytics) | La API, que sirve también el frontend |
| Azure Database for PostgreSQL Flexible Server | Base de datos, con autenticación Entra ID (sin contraseña) |
| Key Vault | La clave de Claude, leída por la API con su identidad administrada |
| Presupuesto mensual ([`infra/budget.bicep`](src/ChatStream.AppHost/infra/budget.bicep)) | Aviso por email al 80 % del gasto real y al 100 % del previsto |

```bash
azd auth login
azd up      # la primera vez pide la clave de Claude, el email del presupuesto y la región
```

> Coste orientativo con la demo encendida: unos 15–40 USD al mes, más el consumo de tokens. `azd down --purge` lo elimina todo.

### Despliegue continuo

El workflow [`ci.yml`](.github/workflows/ci.yml) compila y prueba en cada push y pull request. En `main`, el job **Desplegar en Azure** ejecuta `azd provision` y `azd deploy` autenticándose con **OIDC**: no hay credenciales de Azure guardadas en GitHub. Para activarlo, una sola vez:

```bash
azd pipeline config   # crea la credencial federada y las variables AZURE_* del repositorio
```

Mientras la variable `AZURE_CLIENT_ID` no exista, el job se omite.

## Versiones de paquetes

Todas las versiones de NuGet se fijan en [`Directory.Packages.props`](Directory.Packages.props) (Central Package Management).
