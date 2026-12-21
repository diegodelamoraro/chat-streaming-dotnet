# Tasks

## 1. Estructura de la solución

- [x] 1.1 Crear en `proyectos/chat-streaming-dotnet/` la solución .NET 10 con `ChatStream.AppHost`, `ChatStream.ServiceDefaults`, `ChatStream.Api` y `tests/ChatStream.Api.Tests`; verificar que `dotnet build` termina sin errores
- [x] 1.2 Crear el frontend en `web/` con Vite + React + TypeScript; verificar que `npm run build` genera el build estático
- [x] 1.3 Añadir `.gitignore`, `.editorconfig`, `Directory.Packages.props` con versiones fijadas y un `README.md` inicial; verificar que `git status` no muestra `bin/`, `obj/`, `node_modules/` ni ficheros de secretos
- [x] 1.4 Configurar el AppHost con PostgreSQL (imagen con pgvector), la API y la app Vite; verificar que `dotnet run --project src/ChatStream.AppHost` levanta los tres recursos en el dashboard de Aspire
- [x] 1.5 Configurar ServiceDefaults (OpenTelemetry, health checks `/health` y `/alive`, resiliencia de HttpClient) y referenciarlo desde la API; verificar que `/health` responde 200 y aparecen trazas en el dashboard

## 2. Datos y persistencia

- [x] 2.1 Crear el `DbContext` con Identity, `Conversations` y `Messages`, índices y borrado en cascada según design.md (decisión 9); verificar con una migración inicial que se aplica sobre PostgreSQL
- [x] 2.2 Añadir el índice único parcial de mensajes en estado `generating` (decisión 4); verificar con un test de integración que una segunda inserción `generating` en la misma conversación falla
- [x] 2.3 Implementar la limpieza al arrancar de mensajes `generating` con más de 10 minutos (pasan a `error`); verificar con un test de integración
- [x] 2.4 Preparar la infraestructura de tests de integración (`WebApplicationFactory` + Testcontainers PostgreSQL + `IChatClient` falso configurable); verificar con un test de humo que la API arranca contra el contenedor

## 3. Autenticación (spec `user-auth`)

- [x] 3.1 Configurar Identity con email único, reglas de contraseña (8+ caracteres, letra y dígito) y bloqueo tras 5 fallos durante 5 minutos; verificar con tests de registro correcto, email duplicado con distintas mayúsculas y contraseña débil
- [x] 3.2 Exponer solo registro, login y refresh bajo `/api/auth` con tokens bearer; verificar con tests de login correcto, credenciales inválidas (401 genérico), refresh válido e inválido, y que los endpoints de Identity no usados devuelven 404
- [x] 3.3 Exigir autorización en todos los grupos de endpoints de negocio; verificar con un test que recorre los endpoints protegidos sin token y espera 401
- [x] 3.4 Verificar el bloqueo de cuenta con un test que hace 5 intentos fallidos y comprueba que el sexto con la contraseña correcta se rechaza

## 4. Configuración de proveedores y modelos (spec `llm-provider-config`)

- [x] 4.1 Crear las opciones `Llm` (catálogo de modelos, modelo por defecto, instrucciones del sistema, `MaxOutputTokens`, `MaxHistoryMessages`) con validación al arrancar; verificar con tests unitarios que falla sin modelo por defecto válido y sin credenciales del proveedor, sin mostrar secretos
- [x] 4.2 Implementar la fábrica de `IChatClient` con clave por modelo para Claude, Azure OpenAI, OpenAI y Ollama, con `UseOpenTelemetry()` y `UseLogging()`; verificar con un test que cada modelo habilitado resuelve su cliente
- [x] 4.3 Implementar `GET /api/models` (modelos habilitados, precios y modelo por defecto, sin credenciales); verificar con un test de integración
- [x] 4.4 Documentar en el README cómo añadir un modelo y cómo guardar las claves con `dotnet user-secrets`; verificar siguiendo los pasos con Claude Haiku (clave en user-secrets): la API arranca, `/api/models` lista el modelo y una llamada mínima responde

## 5. Conversaciones (spec `chat-conversations`)

- [x] 5.1 Implementar crear conversación (título y modelo por defecto, rechazo de modelo no habilitado); verificar con tests de integración
- [x] 5.2 Implementar el listado paginado por última actividad (máx. 50, indicador de más páginas, coste acumulado); verificar con tests de orden y paginación
- [x] 5.3 Implementar consultar historial en orden cronológico; verificar con un test de integración
- [x] 5.4 Implementar renombrar (1–100 caracteres tras recortar, marca `TitleIsCustom`) y cambio de modelo; verificar con tests de título válido, vacío y modelo no habilitado
- [x] 5.5 Implementar eliminar con borrado en cascada; verificar que tras borrar no aparece en el listado y el historial devuelve 404
- [x] 5.6 Verificar el aislamiento con tests en los que un segundo usuario intenta leer, renombrar, eliminar y escribir en una conversación ajena y recibe 404

## 6. Mensajes y streaming (spec `chat-streaming`)

- [x] 6.1 Implementar la validación previa del envío (propiedad, longitud 1–8 000, envío en curso → 409) antes de abrir el flujo; verificar con tests de 400, 404 y 409
- [x] 6.2 Construir el contexto con instrucciones del sistema y el historial válido acotado a `MaxHistoryMessages`; verificar con un test que el cliente falso recibe los mensajes esperados y excluye los cancelados/erróneos
- [x] 6.3 Implementar el endpoint SSE con eventos `delta`, `done` y `error` usando el `IChatClient` del modelo de la conversación (o el por defecto si ya no está habilitado); verificar con un test que lee el flujo y comprueba orden de fragmentos y evento final
- [x] 6.4 Guardar el mensaje del usuario y el del asistente (estado `generating` → estado final) y actualizar `LastActivityAt`; verificar con un test que el historial persiste tras la respuesta
- [x] 6.5 Implementar la cancelación con `RequestAborted` y guardado del parcial como `cancelled` con un token no cancelado; verificar con un test que aborta a mitad y comprueba texto parcial y estado
- [x] 6.6 Traducir errores del proveedor, rechazos y truncado a los estados `error`, `rejected` y `truncated` con mensajes aptos para el usuario; verificar con tests usando el cliente falso en cada modo
- [x] 6.7 Desactivar buffering y compresión en la respuesta SSE; verificar con `curl -N` contra la API local que los fragmentos llegan de forma progresiva

## 7. Consumo y coste (spec `usage-tracking`)

- [x] 7.1 Implementar el cálculo de coste (fórmula, 6 decimales, precios del momento) y guardarlo en el mensaje; verificar con tests unitarios, incluido el ejemplo de 1 200/300 tokens = 0,005400 $
- [x] 7.2 Leer el uso de tokens del streaming y guardar `null` cuando el proveedor no lo informa; verificar con tests de respuesta completada y cancelada
- [x] 7.3 Exponer el consumo acumulado en el detalle y el listado de conversaciones; verificar con un test tras dos respuestas
- [x] 7.4 Implementar `GET /api/usage` con totales históricos y del mes en curso del usuario; verificar con un test que excluye datos de otros usuarios y de meses anteriores en el total mensual
- [x] 7.5 Verificar que cambiar los precios en la configuración no altera el coste de mensajes ya guardados (test de integración)

## 8. Título automático

- [x] 8.1 Implementar la cola `Channel` + `BackgroundService` que genera el título tras la primera respuesta completada, con respaldo de truncado a 60 caracteres; verificar con tests de título generado, fallo del modelo y título personalizado conservado

## 9. Frontend

- [x] 9.1 Implementar el cliente HTTP con token en memoria, refresh en `localStorage` y reintento tras 401; verificar con tests de Vitest
- [x] 9.2 Implementar las pantallas de registro, inicio y cierre de sesión con mensajes de validación; verificar manualmente el flujo completo contra la API local
- [x] 9.3 Implementar el parser SSE y el hook `useChatStream` con `stop()` mediante `AbortController`; verificar con tests de Vitest (fragmentos partidos, eventos `done` y `error`)
- [x] 9.4 Implementar la vista de chat: lista de conversaciones, historial, envío, texto progresivo con indicador "generando", botón Detener y avisos de truncado/rechazo/error; verificar manualmente con el cliente falso o Ollama
- [x] 9.5 Implementar renombrar, eliminar (con confirmación), selector de modelo y recarga de la lista tras `done`; verificar manualmente
- [x] 9.6 Renderizar las respuestas como Markdown saneado con resaltado de código; verificar con un test de Vitest que un `<script>` en la respuesta no se ejecuta
- [x] 9.7 Mostrar el consumo por conversación y el resumen del usuario con la etiqueta "estimado"; verificar manualmente
- [x] 9.8 Servir el build de React desde la API en producción con fallback a `index.html`; verificar con `dotnet run` en modo Release que la app carga desde la URL de la API

## 10. CI/CD y despliegue

- [x] 10.1 Crear el workflow de GitHub Actions (restore, build con `-warnaserror`, tests .NET, tests y build del frontend); verificar que pasa en un PR
- [ ] 10.2 Preparar el despliegue con `azd` (Container Apps, PostgreSQL Flexible Server, Key Vault con identidad administrada, Log Analytics); verificar con `azd up` que la app responde en la URL pública
- [ ] 10.3 Añadir el job de despliegue en `main` con OIDC (sin secretos de larga duración); verificar que un push a `main` despliega
- [ ] 10.4 Añadir cabeceras de seguridad (CSP estricta, HSTS) y alerta de presupuesto en Azure; verificar las cabeceras con las herramientas del navegador

## 11. Verificación final y portafolio

- [ ] 11.1 Recorrer en la URL pública todos los escenarios de las specs (registro, chat en streaming, detener, cambiar de modelo, renombrar, eliminar, consumo); verificar que se cumplen y anotar cualquier desviación
- [ ] 11.2 Completar el README del proyecto (demo, capturas, diagrama de arquitectura, decisiones clave, cómo ejecutarlo) y grabar el vídeo de 2 minutos; verificar que el README enlaza demo y vídeo
- [ ] 11.3 Actualizar `Plan-Carrera-FullStack-IA-DotNet/03-proyectos-portafolio/proyecto-1-chat-streaming.md` con los enlaces al repo y la demo; verificar que los enlaces funcionan

## Workflow follow-up

- Archivar el cambio con `openspec archive chat-streaming-dotnet` cuando todas las tareas estén completas y revisadas.
- Verificar que las specs quedan en `openspec/specs/` tras archivar.
