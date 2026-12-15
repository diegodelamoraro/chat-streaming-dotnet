using ChatStream.Api.Data;

namespace ChatStream.Api.Tests.Infrastructure;

/// <summary>Crea datos de prueba aislados (cada llamada usa un usuario nuevo).</summary>
public static class TestData
{
    public static async Task<Conversation> CreateConversationAsync(AppDbContext db, DateTimeOffset? now = null)
    {
        var timestamp = now ?? DateTimeOffset.UtcNow;
        var email = $"user-{Guid.NewGuid():N}@test.local";
        var user = new AppUser
        {
            UserName = email,
            NormalizedUserName = email.ToUpperInvariant(),
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
        };
        var conversation = new Conversation
        {
            UserId = user.Id,
            ModelId = "fake-model",
            CreatedAt = timestamp,
            LastActivityAt = timestamp,
        };
        db.Users.Add(user);
        db.Conversations.Add(conversation);
        await db.SaveChangesAsync();
        return conversation;
    }

    public static Message AssistantMessage(Guid conversationId, MessageStatus status, DateTimeOffset createdAt) => new()
    {
        ConversationId = conversationId,
        Role = MessageRole.Assistant,
        Status = status,
        ModelId = "fake-model",
        CreatedAt = createdAt,
    };
}
