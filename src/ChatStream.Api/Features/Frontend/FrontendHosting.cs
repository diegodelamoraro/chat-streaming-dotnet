namespace ChatStream.Api.Features.Frontend;

/// <summary>
/// En producción la API sirve el build de React desde <c>wwwroot</c> (design.md, decisión 11): misma URL,
/// sin CORS y un solo contenedor. En desarrollo no hay <c>wwwroot</c>: la app la sirve Vite con su proxy a /api.
/// </summary>
public static class FrontendHosting
{
    /// <summary>
    /// CSP estricta: solo scripts, estilos y conexiones del propio origen. Mitiga el riesgo del token de
    /// renovación en localStorage (design.md, riesgos) junto con el saneado del Markdown.
    /// </summary>
    public const string ContentSecurityPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; font-src 'self'; " +
        "connect-src 'self'; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";

    /// <summary>
    /// Build de React: cabeceras de seguridad, archivos estáticos y fallback a index.html. Va antes de la
    /// autenticación porque el build es público y la política por defecto (exigir usuario) se aplica a
    /// cualquier petición sin endpoint.
    /// </summary>
    public static WebApplication UseFrontend(this WebApplication app)
    {
        app.Use((context, next) =>
        {
            if (!IsApi(context))
            {
                var headers = context.Response.Headers;
                headers.ContentSecurityPolicy = ContentSecurityPolicy;
                headers.XContentTypeOptions = "nosniff";
                headers["Referrer-Policy"] = "no-referrer";
            }
            return next(context);
        });

        app.UseStaticFiles(new StaticFileOptions
        {
            OnPrepareResponse = ctx =>
            {
                // Los archivos de /assets llevan hash en el nombre: se pueden cachear para siempre.
                ctx.Context.Response.Headers.CacheControl = ctx.Context.Request.Path.StartsWithSegments("/assets")
                    ? "public, max-age=31536000, immutable"
                    : "no-cache";
            },
        });

        // Fallback de la SPA como middleware y no como endpoint: un endpoint "catch-all" entra en la
        // selección de rutas y puede ganar a uno de la API (p. ej. un POST sin Content-Type). Aquí solo se
        // actúa cuando el enrutado no encontró nada: navegación GET/HEAD fuera de /api y sin extensión.
        app.Use(async (context, next) =>
        {
            if (context.GetEndpoint() is null && IsNavigation(context))
            {
                var index = app.Environment.WebRootFileProvider.GetFileInfo("index.html");
                if (index.Exists && index.PhysicalPath is not null)
                {
                    context.Response.ContentType = "text/html; charset=utf-8";
                    context.Response.Headers.CacheControl = "no-cache";
                    await context.Response.SendFileAsync(index.PhysicalPath, context.RequestAborted);
                    return;
                }
            }
            await next(context);
        });

        return app;
    }

    private static bool IsApi(HttpContext context) => context.Request.Path.StartsWithSegments("/api");

    private static bool IsNavigation(HttpContext context) =>
        (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method)) &&
        !IsApi(context) &&
        !Path.HasExtension(context.Request.Path.Value);
}
