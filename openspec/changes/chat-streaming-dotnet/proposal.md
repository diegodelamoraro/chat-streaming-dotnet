# Proposal

## Why

Es el primer proyecto del portafolio para conseguir un puesto remoto de Full Stack AI Engineer con .NET. Tiene que demostrar, en una aplicación desplegada y pública, que domino el stack base que piden las ofertas: React + ASP.NET Core (.NET 10) + Microsoft.Extensions.AI + EF Core + Azure. Este proyecto también es la base técnica sobre la que se construirán los proyectos 2 (RAG) y 3 (agente).

## What Changes

Se crea desde cero una aplicación de chat con IA, **ChatStream**, en una solución nueva:

- Registro e inicio de sesión de usuarios con email y contraseña (tokens bearer); cada usuario solo ve sus propias conversaciones.
- Gestión de conversaciones: crear, listar, abrir, renombrar y eliminar. El historial completo se guarda en base de datos.
- Envío de mensajes con respuesta del modelo **en streaming** (token a token) mediante Server-Sent Events, con posibilidad de cancelar la generación.
- Selección del proveedor/modelo de IA **por configuración** (Claude, Azure OpenAI, OpenAI u Ollama) gracias a la abstracción `IChatClient`, sin cambiar código. El usuario puede elegir entre los modelos habilitados.
- Registro de tokens de entrada/salida y cálculo del **coste estimado** por mensaje y por conversación.
- Frontend React + TypeScript con la interfaz de chat, lista de conversaciones, selector de modelo e indicador de consumo.
- Orquestación local con .NET Aspire, tests xUnit, CI en GitHub Actions y despliegue en Azure Container Apps con secretos en Key Vault.

Fuera de alcance (para proyectos posteriores): RAG sobre documentos, herramientas/agentes, subida de archivos, Microsoft Entra ID, conversaciones compartidas entre usuarios.

## Capabilities

### New Capabilities
- `user-auth`: registro, inicio de sesión, renovación de sesión y protección de endpoints por usuario.
- `chat-conversations`: ciclo de vida de las conversaciones y persistencia de su historial de mensajes, aislado por usuario.
- `chat-streaming`: envío de un mensaje y entrega de la respuesta del modelo en streaming, incluida cancelación y gestión de errores.
- `llm-provider-config`: configuración de proveedores y modelos de IA disponibles, y selección del modelo por conversación.
- `usage-tracking`: registro de tokens consumidos y cálculo de coste estimado por mensaje y por conversación.

### Modified Capabilities
_Ninguna: es un proyecto nuevo, no hay specs existentes._

## Impact

- **Código nuevo:** solución .NET en `proyectos/chat-streaming-dotnet/` (API ASP.NET Core, AppHost de Aspire, ServiceDefaults, tests) y frontend React en el mismo repositorio.
- **APIs nuevas:** endpoints REST bajo `/api` (auth, conversaciones, modelos, uso) y un endpoint SSE para el streaming de respuestas.
- **Dependencias:** Microsoft.Extensions.AI, SDK oficial de Anthropic para C#, ASP.NET Core Identity, EF Core + Npgsql, .NET Aspire, xUnit + Testcontainers; en el frontend, React + Vite + TypeScript.
- **Infraestructura:** PostgreSQL, Azure Container Apps, Azure Key Vault, GitHub Actions.
- **Coste:** las llamadas a modelos de IA tienen coste por token; se usará un modelo económico por defecto y límites de longitud de mensaje.
