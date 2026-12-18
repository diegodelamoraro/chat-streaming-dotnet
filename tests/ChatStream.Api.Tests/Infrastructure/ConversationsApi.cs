using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ChatStream.Api.Data;
using ChatStream.Api.Features.Conversations;

namespace ChatStream.Api.Tests.Infrastructure;

/// <summary>Atajos para los tests de conversaciones.</summary>
public static class ConversationsApi
{
    /// <summary>Mismas opciones que la API: camelCase y enums como texto.</summary>
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>Cliente con un usuario nuevo ya autenticado.</summary>
    public static async Task<HttpClient> NewUserClientAsync(this ChatStreamApiFactory factory)
    {
        var client = factory.CreateClient();
        var tokens = await AuthApi.RegisterAndLoginAsync(client);
        return client.WithToken(tokens.AccessToken);
    }

    public static async Task<ConversationDto> CreateConversationAsync(this HttpClient client, object? body = null)
    {
        var response = await client.PostAsJsonAsync("/api/conversations", body ?? new { });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ConversationDto>(Json))!;
    }

    public static async Task<ConversationPage> ListConversationsAsync(this HttpClient client, string query = "")
    {
        var response = await client.GetAsync($"/api/conversations{query}");
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ConversationPage>(Json))!;
    }

    public static async Task<ConversationDetailDto> GetConversationAsync(this HttpClient client, Guid id)
    {
        var response = await client.GetAsync($"/api/conversations/{id}");
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ConversationDetailDto>(Json))!;
    }

    public static Task<HttpResponseMessage> PatchConversationAsync(this HttpClient client, Guid id, object body) =>
        client.PatchAsJsonAsync($"/api/conversations/{id}", body);

    /// <summary>Fija la última actividad directamente en la base de datos.</summary>
    public static Task SetLastActivityAsync(this ChatStreamApiFactory factory, Guid id, DateTimeOffset at) =>
        factory.WithDbAsync(async db =>
        {
            var conversation = await db.Conversations.FindAsync(id);
            conversation!.LastActivityAt = at;
            await db.SaveChangesAsync();
        });

    public static Task AddMessagesAsync(this ChatStreamApiFactory factory, params Message[] messages) =>
        factory.WithDbAsync(async db =>
        {
            db.Messages.AddRange(messages);
            await db.SaveChangesAsync();
        });

    public static Message UserMessage(Guid conversationId, string content, DateTimeOffset createdAt) => new()
    {
        ConversationId = conversationId,
        Role = MessageRole.User,
        Content = content,
        Status = MessageStatus.Completed,
        CreatedAt = createdAt,
    };

    public static Message AssistantMessage(
        Guid conversationId, string content, DateTimeOffset createdAt,
        MessageStatus status = MessageStatus.Completed, decimal? costUsd = null) => new()
    {
        ConversationId = conversationId,
        Role = MessageRole.Assistant,
        Content = content,
        Status = status,
        ModelId = ChatStreamApiFactory.DefaultModelId,
        CostUsd = costUsd,
        CreatedAt = createdAt,
    };
}
