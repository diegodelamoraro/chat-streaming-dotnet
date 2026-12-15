using Microsoft.AspNetCore.Identity;

namespace ChatStream.Api.Data;

public class AppUser : IdentityUser
{
    public List<Conversation> Conversations { get; set; } = [];
}

public class Conversation
{
    public const string DefaultTitle = "Nueva conversación";

    public Guid Id { get; set; } = Guid.CreateVersion7();
    public required string UserId { get; set; }
    public string Title { get; set; } = DefaultTitle;

    /// <summary>True cuando el usuario ha puesto el título a mano (no se genera automáticamente).</summary>
    public bool TitleIsCustom { get; set; }

    public required string ModelId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset LastActivityAt { get; set; }

    public AppUser? User { get; set; }
    public List<Message> Messages { get; set; } = [];
}

public class Message
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid ConversationId { get; set; }
    public MessageRole Role { get; set; }
    public string Content { get; set; } = "";
    public MessageStatus Status { get; set; }

    /// <summary>Modelo que generó la respuesta (solo mensajes del asistente).</summary>
    public string? ModelId { get; set; }

    /// <summary>Null = el proveedor no informó del consumo ("desconocido").</summary>
    public int? InputTokens { get; set; }
    public int? OutputTokens { get; set; }

    /// <summary>Coste estimado en USD con los precios vigentes al generar la respuesta.</summary>
    public decimal? CostUsd { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public Conversation? Conversation { get; set; }
}

public enum MessageRole
{
    User,
    Assistant,
}

public enum MessageStatus
{
    Completed,
    Generating,
    Cancelled,
    Error,
    Rejected,
    Truncated,
}
