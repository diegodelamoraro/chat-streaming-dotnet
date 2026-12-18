using System.Net;
using ChatStream.Api.Data;
using Microsoft.Extensions.AI;

namespace ChatStream.Api.Features.Messages;

/// <summary>
/// Traduce el resultado del proveedor a estados del mensaje y a mensajes aptos para el usuario,
/// sin exponer detalles internos (spec <c>chat-streaming</c>: errores, rechazo y truncado).
/// </summary>
public static class ProviderErrors
{
    public const string RateLimitedMessage =
        "El servicio de IA está recibiendo demasiadas peticiones. Inténtalo de nuevo en unos momentos.";

    public const string GenericErrorMessage =
        "No se pudo completar la respuesta por un error del servicio de IA. Inténtalo de nuevo.";

    /// <summary>Estado final de una respuesta que terminó sin excepción.</summary>
    public static MessageStatus StatusFor(ChatFinishReason? finishReason)
    {
        if (finishReason == ChatFinishReason.Length)
            return MessageStatus.Truncated;
        if (finishReason == ChatFinishReason.ContentFilter)
            return MessageStatus.Rejected;
        return MessageStatus.Completed;
    }

    public static string UserMessageFor(Exception exception) =>
        IsRateLimited(exception) ? RateLimitedMessage : GenericErrorMessage;

    /// <summary>
    /// Cada SDK señala el 429 a su manera: <see cref="HttpRequestException"/> (OllamaSharp),
    /// <c>ClientResultException.Status</c> (OpenAI / Azure OpenAI) o <c>AnthropicRateLimitException</c>.
    /// Se revisa la cadena de excepciones buscando el código 429 o un tipo de "rate limit".
    /// </summary>
    public static bool IsRateLimited(Exception exception)
    {
        for (var e = exception; e is not null; e = e.InnerException)
        {
            if (e is HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests })
                return true;
            if (e.GetType().Name.Contains("RateLimit", StringComparison.Ordinal))
                return true;
            if (StatusCodeOf(e) == 429)
                return true;
        }
        return false;
    }

    private static int? StatusCodeOf(Exception e)
    {
        foreach (var name in (string[])["StatusCode", "Status"])
        {
            var value = e.GetType().GetProperty(name)?.GetValue(e);
            switch (value)
            {
                case int code:
                    return code;
                case HttpStatusCode code:
                    return (int)code;
            }
        }
        return null;
    }
}
