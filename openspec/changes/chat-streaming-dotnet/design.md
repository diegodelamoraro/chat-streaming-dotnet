# Design

## Context

Proyecto nuevo, sin código previo (ver proposal.md - Why). Restricciones que condicionan el diseño:

- Es una pieza de portafolio: debe arrancar en local con un solo comando, desplegarse en Azure con una URL pública y no contener secretos en el repositorio.
- Las ofertas objetivo piden ASP.NET Core, Microsoft.Extensions.AI, EF Core, Azure y React; el diseño prioriza esas tecnologías frente a alternativas equivalentes.
- Será la base de los proyectos 2 (RAG) y 3 (agente): la estructura debe admitir añadir funcionalidades sin reescribir.
- El código vivirá en `proyectos/chat-streaming-dotnet/`, dentro de este mismo repositorio (es la única raíz de edición permitida). Más adelante podrá extraerse a un repositorio propio de GitHub.

## Goals / Non-Goals

**Goals:**
- Streaming de extremo a extremo (proveedor → API → navegador) con cancelación real que deje de consumir tokens.
- Cambiar de proveedor o modelo solo con configuración.
- Datos de consumo exactos por mensaje, inmutables ante cambios de precios.
- Tests automáticos del flujo de streaming sin gastar dinero en llamadas reales.

**Non-Goals:**
- Escalado horizontal masivo o alta disponibilidad multi-región.
- Cuotas o presupuestos por usuario (ver Open Questions).
- Recuperación de contraseña por email, confirmación de email y 2FA.
- Renderizado avanzado (subida de archivos, imágenes, voz).

## Decisions

### 1. Estructura de la solución

```
chat-streaming-dotnet/               # repositorio propio del proyecto
├── openspec/                        # este cambio y, tras archivarlo, las specs
├── azure.yaml                       # azd: aprovisiona a partir del modelo de Aspire
├── src/
│   ├── ChatStream.AppHost/          # .NET Aspire: orquesta Postgres, API y frontend
│   ├── ChatStream.ServiceDefaults/  # OpenTelemetry, health checks, resiliencia
│   └── ChatStream.Api/              # ASP.NET Core Minimal APIs
│       └── Features/                # Auth, Conversations, Messages, Models, Usage
├── web/                             # React + TypeScript + Vite
├── tests/
│   └── ChatStream.Api.Tests/        # xUnit: unitarios + integración
└── .github/workflows/
```

La API se organiza por **funcionalidad** (vertical slices): cada carpeta de `Features/` contiene sus endpoints, DTOs y lógica. *Alternativa descartada:* Clean Architecture en varias capas/proyectos; añade ceremonia sin beneficio en un proyecto de este tamaño.

### 2. Autenticación: ASP.NET Core Identity con tokens bearer

Se usa ASP.NET Core Identity con los endpoints de API de Identity (registro, login y refresh con tokens bearer), montados bajo `/api/auth`, y PostgreSQL como almacén. Configuración: email único, contraseña mínima de 8 caracteres con letra y dígito, bloqueo tras 5 fallos durante 5 minutos (coincide con los valores por defecto de Identity).

- *Alternativa:* JWT hecho a mano → más código propio de seguridad y más riesgo.
- *Alternativa:* Microsoft Entra ID → requiere tenant de Azure y complica la demo pública; se deja para un proyecto posterior.
- Los endpoints adicionales que trae Identity (confirmación de email, 2FA, recuperación) **no se exponen**: se mapean solo los necesarios para cumplir la spec `user-auth`.
- Frontend: el token de acceso se guarda en memoria y el de renovación en `localStorage`; un interceptor renueva el token al recibir 401 y reintenta una vez.

### 3. Streaming: POST + Server-Sent Events con `fetch`

`POST /api/conversations/{id}/messages` valida la petición (existencia, propiedad, longitud, envío en curso) **antes** de abrir el flujo, de modo que esos errores se devuelven como respuestas HTTP normales (400/404/409 con ProblemDetails). Si todo es válido, responde `text/event-stream` usando `TypedResults.ServerSentEvents` con tres tipos de evento:

| Evento | Contenido |
|---|---|
| `delta` | `{ text }` — fragmento de texto |
| `done` | `{ messageId, status, inputTokens, outputTokens, costUsd }` — `status`: completed / truncated / rejected |
| `error` | `{ messageId, message }` — mensaje apto para el usuario |

El cliente usa `fetch` + `ReadableStream` + `AbortController`.
- *Alternativa:* `EventSource` → solo admite GET y no permite cabecera `Authorization`.
- *Alternativa:* SignalR → bidireccional, pero más infraestructura y no aporta nada para un flujo unidireccional; se valorará en el proyecto 3 (aprobaciones en tiempo real).

### 4. Un solo envío en curso por conversación

Al empezar una respuesta se inserta el mensaje del asistente con estado `generating`. Un **índice único parcial** en PostgreSQL sobre `conversation_id WHERE status = 'generating'` hace que un segundo envío simultáneo falle al insertar → la API responde 409. Funciona aunque haya varias instancias de la API.
- *Alternativa:* bloqueo en memoria (`SemaphoreSlim` por conversación) → no funciona con más de una réplica.
- Un mensaje que quede en `generating` por una caída del proceso se marca como `error` al arrancar la API (limpieza de huérfanos con antigüedad > 10 min).

### 5. Cancelación

El `CancellationToken` de la petición (`HttpContext.RequestAborted`) se pasa a la llamada de streaming del `IChatClient`; si el cliente aborta o se desconecta, el proveedor deja de generar. El guardado del texto parcial con estado `cancelled` se hace con un token **no** cancelado, para que no se pierda.

### 6. Abstracción de proveedores con Microsoft.Extensions.AI

- Catálogo de modelos en configuración (`Llm:Models`, `Llm:DefaultModelId`, `Llm:SystemPrompt`, `Llm:MaxOutputTokens`), ligado a una clase de opciones con validación al arrancar (`ValidateOnStart`) que cubre las specs de modelo por defecto y credenciales.
- Por cada modelo habilitado se registra un `IChatClient` **con clave** (keyed service) igual al id interno del modelo, construido por una fábrica según el proveedor:

| Proveedor | Cliente |
|---|---|
| Claude | SDK oficial de Anthropic para C# (integración `IChatClient`) |
| Azure OpenAI | Azure.AI.OpenAI + adaptador de Microsoft.Extensions.AI |
| OpenAI | OpenAI + adaptador de Microsoft.Extensions.AI |
| Ollama | OllamaSharp (implementa `IChatClient`) |

- Pipeline común: `UseOpenTelemetry()` + `UseLogging()`. **No** se activa la invocación de funciones (no hay herramientas en este proyecto).
- El resto del código solo depende de `IChatClient`; ningún endpoint conoce el SDK concreto.
- Catálogo inicial. El modelo por defecto es **Claude Haiku 5.5** porque la demo es pública y cualquiera que se registre consume tokens; Opus queda disponible para quien lo elija en el selector:

| Id | Proveedor | Modelo | $ entrada / salida por millón |
|---|---|---|---|
| `claude-haiku` | Claude | `claude-haiku-5-5` | 0,10 / 0,50 (**por defecto**) |
| `claude-opus` | Claude | `claude-opus-5-5` | 4 / 20 |
| `local-ollama` | Ollama | configurable | 0 / 0 |

- *Alternativa:* Semantic Kernel → más pesado de lo necesario para un chat sin herramientas; se usará en el proyecto 3.

### 7. Contexto enviado al modelo

Se envían las instrucciones del sistema y los mensajes anteriores con estado `completed` o `truncated`, hasta un máximo configurable (`Llm:MaxHistoryMessages`, por defecto 50, los más recientes), para acotar coste y no superar la ventana de contexto. Los mensajes cancelados, con error o rechazados no se reenvían.

### 8. Consumo y estados de finalización

- Los tokens se toman del contenido de uso (`UsageContent`) que emiten las actualizaciones del streaming de `IChatClient`. Si no llega (cancelación, error), se guardan como `null` (= "desconocido") y coste `null`.
- El motivo de finalización se traduce a estado: `Length` → `truncated`, `ContentFilter` → `rejected`, fin normal → `completed`.
- El coste se calcula al terminar cada respuesta con los precios del modelo **en ese momento** y se guarda en el propio mensaje (`decimal(18,6)`). Los totales por conversación y por usuario se calculan con `SUM` sobre los mensajes → no hay contadores que se desincronicen y los cambios de precios no afectan al histórico.

### 9. Modelo de datos (EF Core + PostgreSQL)

| Tabla | Campos principales |
|---|---|
| `AspNetUsers` y tablas de Identity | Gestionadas por Identity |
| `Conversations` | `Id` (Guid), `UserId`, `Title`, `TitleIsCustom`, `ModelId`, `CreatedAt`, `LastActivityAt` |
| `Messages` | `Id` (Guid), `ConversationId`, `Role` (user/assistant), `Content`, `Status` (completed/generating/cancelled/error/rejected/truncated), `ModelId`, `InputTokens?`, `OutputTokens?`, `CostUsd?`, `CreatedAt` |

- Índices: `Conversations(UserId, LastActivityAt DESC)`, `Messages(ConversationId, CreatedAt)` y el índice único parcial de la decisión 4.
- Borrado en cascada de mensajes al eliminar una conversación.
- Todas las consultas filtran por `UserId` del token; una conversación de otro usuario simplemente "no se encuentra" → 404 (spec de aislamiento).
- Migraciones con EF Core; se aplican al arrancar en desarrollo y como paso del despliegue en Azure.
- La imagen de PostgreSQL local incluye pgvector para reutilizarla en el proyecto 2.

### 10. Título automático en segundo plano

Al terminar la primera respuesta completada, si `TitleIsCustom` es falso, se encola la conversación en un `Channel` procesado por un `BackgroundService` que pide al modelo por defecto un título corto (máx. 60 caracteres). Si falla, se usa el primer mensaje del usuario truncado a 60 caracteres. El frontend vuelve a cargar la lista de conversaciones tras el evento `done`. Así el título no retrasa la respuesta.

### 11. Frontend

- Vite + React + TypeScript; TanStack Query para las llamadas REST y la caché; un hook propio `useChatStream` para leer el SSE, acumular texto y exponer `stop()`.
- Respuestas renderizadas como Markdown (con resaltado de código) y saneadas contra XSS.
- Pantallas: inicio de sesión/registro, chat (lista de conversaciones, mensajes, selector de modelo, botón Detener, indicador de consumo con la etiqueta "estimado").
- En producción, el build estático lo sirve la propia API (misma URL → sin CORS y un solo contenedor). *Alternativa:* Azure Static Web Apps → otro recurso y CORS que configurar.

### 12. Observabilidad y resiliencia

- ServiceDefaults: OpenTelemetry (trazas de ASP.NET Core, EF Core, HttpClient y de Microsoft.Extensions.AI), health checks `/health` y `/alive`.
- Reintentos: el SDK de Anthropic ya reintenta; para clientes basados en `HttpClient` se usa el handler de resiliencia estándar. No se apilan dos capas de reintentos.
- Logs estructurados sin contenido de mensajes ni secretos.

### 13. Tests

- **Unitarios:** cálculo de coste, traducción de motivos de finalización, validación de opciones.
- **Integración:** `WebApplicationFactory` + Testcontainers (PostgreSQL real) + un `IChatClient` **falso** que emite fragmentos deterministas, simula errores, rechazos, truncado y esperas largas. Cubre SSE, 409 por envío simultáneo, cancelación, aislamiento entre usuarios y auth.
- **Frontend:** Vitest para el parser de SSE y el hook `useChatStream`.
- Ningún test llama a un proveedor real.

### 14. Despliegue en Azure

- Aspire + Azure Developer CLI (`azd`) para aprovisionar: Azure Container Apps (API + frontend estático), Azure Database for PostgreSQL Flexible Server, Key Vault y Log Analytics.
- La API accede a Key Vault con **identidad administrada**; las claves de los proveedores solo existen en Key Vault (producción) y en `dotnet user-secrets` (local).
- GitHub Actions: build + tests en cada push/PR; despliegue en `main` autenticando en Azure con OIDC (credenciales federadas, sin secretos de larga duración).
- Detalle de la implementación (grupo 10):
  - El AppHost solo añade los recursos de Azure en modo publicación; en local todo sigue en contenedores y la app la sirve Vite.
  - PostgreSQL usa autenticación **Entra ID**: la identidad administrada de la API es administradora del servidor y no existe contraseña de base de datos.
  - La clave de Claude entra como parámetro secreto de Aspire, se guarda en Key Vault y el Container App la lee como referencia a Key Vault con su identidad.
  - La API sirve el build de React (imagen en Release), aplica migraciones al arrancar y confía en `X-Forwarded-Proto` del ingress para HSTS.
  - En CI, los parámetros de Aspire (clave de Claude, email del presupuesto) los guarda `azd pipeline config` en el secreto `AZD_INITIAL_ENVIRONMENT_CONFIG`. Es un secreto de la aplicación, no una credencial de Azure.
- **Opción a evaluar para Claude: federación de identidades de carga de trabajo.** La Claude Console permite configurar una federación en la que la identidad administrada del Container App obtiene acceso temporal a la API sin clave. Si se adopta, en producción no habría clave de Claude que guardar en Key Vault ni rotar; en local seguiría usándose una clave en `dotnet user-secrets`, porque el PC de desarrollo no tiene esa identidad. Adoptarla exige que `LlmSetup` y `LlmOptionsValidator` acepten la federación como alternativa a `Llm:Providers:Claude:ApiKey`.
  - **Decisión (grupo 10):** de momento se mantiene la clave en Key Vault, que no cambia el código de la API y ya cumple "sin secretos en el repo ni en la configuración". La federación queda como mejora posterior, cuando haya una cuenta de Azure con la que probarla.

## Risks / Trade-offs

- **[Coste]** Una demo pública con registro abierto permite que cualquiera consuma tokens → límite de longitud de mensaje (8 000 caracteres), `MaxOutputTokens` configurable, historial acotado, Claude Haiku 5.5 como modelo por defecto y alerta de presupuesto en Azure.
- **[Precio por tramos de Haiku 5.5]** el precio de 0,10 / 0,50 $ se aplica a peticiones de hasta 100K tokens de entrada; por encima sube a 0,50 / 2,50 $. El catálogo guarda un único precio por modelo, así que una petición que supere ese tamaño se estimaría por debajo → con el límite de 8 000 caracteres por mensaje y `MaxHistoryMessages` normalmente no se llega; si se llegara, ampliar el catálogo con precios por tramo en un cambio posterior.
- **[Refresh token en localStorage]** expuesto ante XSS → saneado de Markdown, Content-Security-Policy estricta y tokens de acceso de vida corta. Aceptable para un proyecto de portafolio; documentarlo en el README.
- **[Diferencias entre proveedores]** no todos informan del uso o del motivo de finalización igual → se tratan como "desconocido" en lugar de inventar valores; tests con el cliente falso cubren ambos casos.
- **[API de los paquetes de IA en evolución]** Microsoft.Extensions.AI y las integraciones de proveedores cambian con frecuencia → fijar versiones en el proyecto y aislar la creación de clientes en una sola fábrica.
- **[Proxies que agrupan la respuesta]** algunos proxies almacenan en búfer y rompen el streaming → desactivar buffering/compresión en la respuesta SSE y verificarlo en Azure Container Apps.
- **[Mensajes huérfanos en `generating`]** tras una caída → limpieza al arrancar (decisión 4).

## Migration Plan

Proyecto nuevo: no hay datos que migrar.
1. Desarrollo local con Aspire (`dotnet run --project src/ChatStream.AppHost`).
2. Primer despliegue con `azd up`; migraciones de EF aplicadas en el arranque de la versión.
3. **Rollback:** volver a la revisión anterior de Container Apps; las migraciones deben ser aditivas para que la versión anterior siga funcionando con el esquema nuevo.

## Open Questions

- ¿Añadir cuotas diarias por usuario (tokens o coste) si la demo pública recibe abuso? Se haría en un cambio posterior con su propia spec.
- Nombre de dominio personalizado para la demo (por defecto, la URL de Container Apps).
- ~~¿Usar federación de identidades en lugar de una clave de Claude en Key Vault?~~ Resuelta en la decisión 14: clave en Key Vault por ahora; la federación queda como mejora posterior.
