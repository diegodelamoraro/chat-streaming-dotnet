using System.Net;
using ChatStream.Api.Data;
using ChatStream.Api.Tests.Infrastructure;

namespace ChatStream.Api.Tests.Conversations;

/// <summary>Tarea 5.3 — Requirement: Consultar historial de una conversación.</summary>
[Collection(ApiCollection.Name)]
public class ConversationHistoryTests(ChatStreamApiFactory factory)
{
    private static readonly DateTimeOffset T0 = new(2026, 2, 1, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Devuelve_todos_los_mensajes_en_orden_cronologico_con_rol_contenido_fecha_y_estado()
    {
        var client = await factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync();

        // Se insertan desordenados para comprobar que el orden lo da la fecha, no la inserción.
        await factory.AddMessagesAsync(
            ConversationsApi.AssistantMessage(conversation.Id, "Respuesta 2 (detenida)", T0.AddSeconds(30), MessageStatus.Cancelled),
            ConversationsApi.UserMessage(conversation.Id, "Pregunta 1", T0),
            ConversationsApi.UserMessage(conversation.Id, "Pregunta 2", T0.AddSeconds(20)),
            ConversationsApi.AssistantMessage(conversation.Id, "Respuesta 1", T0.AddSeconds(10), costUsd: 0.000420m));

        var detail = await client.GetConversationAsync(conversation.Id);

        Assert.Equal(conversation.Id, detail.Conversation.Id);
        Assert.Equal(
            [
                (MessageRole.User, "Pregunta 1", MessageStatus.Completed, T0),
                (MessageRole.Assistant, "Respuesta 1", MessageStatus.Completed, T0.AddSeconds(10)),
                (MessageRole.User, "Pregunta 2", MessageStatus.Completed, T0.AddSeconds(20)),
                (MessageRole.Assistant, "Respuesta 2 (detenida)", MessageStatus.Cancelled, T0.AddSeconds(30)),
            ],
            detail.Messages.Select(m => (m.Role, m.Content, m.Status, m.CreatedAt)));
        Assert.Equal(0.000420m, detail.Messages[1].CostUsd);
        Assert.Equal(0.000420m, detail.Conversation.CostUsd);
    }

    [Fact]
    public async Task Roles_y_estados_se_devuelven_como_texto()
    {
        var client = await factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync();
        await factory.AddMessagesAsync(
            ConversationsApi.UserMessage(conversation.Id, "Hola", T0),
            ConversationsApi.AssistantMessage(conversation.Id, "Parcial", T0.AddSeconds(1), MessageStatus.Truncated));

        var json = await client.GetStringAsync($"/api/conversations/{conversation.Id}");

        Assert.Contains("\"role\":\"user\"", json);
        Assert.Contains("\"role\":\"assistant\"", json);
        Assert.Contains("\"status\":\"truncated\"", json);
    }

    [Fact]
    public async Task Una_conversacion_nueva_no_tiene_mensajes()
    {
        var client = await factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync();

        var detail = await client.GetConversationAsync(conversation.Id);

        Assert.Empty(detail.Messages);
    }

    [Fact]
    public async Task Una_conversacion_inexistente_devuelve_404()
    {
        var client = await factory.NewUserClientAsync();

        var response = await client.GetAsync($"/api/conversations/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
