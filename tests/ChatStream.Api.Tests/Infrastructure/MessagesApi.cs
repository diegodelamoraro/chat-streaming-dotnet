using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text.Json;
using ChatStream.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace ChatStream.Api.Tests.Infrastructure;

public sealed record SseEvent(string Type, string Data)
{
    public T As<T>() => JsonSerializer.Deserialize<T>(Data, ConversationsApi.Json)!;
}

/// <summary>Atajos para enviar mensajes y leer el flujo SSE en los tests.</summary>
public static class MessagesApi
{
    /// <summary>Envía un mensaje y devuelve la respuesta en cuanto llegan las cabeceras (sin esperar al flujo).</summary>
    public static Task<HttpResponseMessage> SendMessageAsync(
        this HttpClient client, Guid conversationId, string? content, CancellationToken ct = default)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/conversations/{conversationId}/messages")
        {
            Content = JsonContent.Create(new { content }),
        };
        return client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
    }

    /// <summary>Envía un mensaje y lee el flujo completo.</summary>
    public static async Task<List<SseEvent>> SendAndReadAllAsync(this HttpClient client, Guid conversationId, string content)
    {
        using var response = await client.SendMessageAsync(conversationId, content);
        response.EnsureSuccessStatusCode();
        return await response.ReadAllEventsAsync();
    }

    public static async Task<List<SseEvent>> ReadAllEventsAsync(this HttpResponseMessage response)
    {
        var events = new List<SseEvent>();
        await foreach (var e in response.ReadEventsAsync())
            events.Add(e);
        return events;
    }

    public static async IAsyncEnumerable<SseEvent> ReadEventsAsync(
        this HttpResponseMessage response, [EnumeratorCancellation] CancellationToken ct = default)
    {
        var stream = await response.Content.ReadAsStreamAsync(ct);
        await foreach (var item in SseParser.Create(stream).EnumerateAsync(ct))
            yield return new SseEvent(item.EventType, item.Data);
    }

    /// <summary>Espera a que la respuesta del asistente salga de "generating" (p. ej. tras cancelar).</summary>
    public static async Task<Message> WaitForFinalAssistantMessageAsync(this ChatStreamApiFactory factory, Guid conversationId)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (true)
        {
            var message = await factory.WithDbAsync(db => db.Messages
                .Where(m => m.ConversationId == conversationId && m.Role == MessageRole.Assistant)
                .OrderByDescending(m => m.CreatedAt)
                .FirstAsync());
            if (message.Status != MessageStatus.Generating)
                return message;
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException("La respuesta sigue en estado Generating.");
            await Task.Delay(50);
        }
    }

    public static Task<List<Message>> StoredMessagesAsync(this ChatStreamApiFactory factory, Guid conversationId) =>
        factory.WithDbAsync(db => db.Messages
            .Where(m => m.ConversationId == conversationId)
            .OrderBy(m => m.CreatedAt).ThenBy(m => m.Id)
            .ToListAsync());
}
