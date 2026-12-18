using System.Net;
using ChatStream.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ChatStream.Api.Tests.Conversations;

/// <summary>Tarea 5.5 — Requirement: Eliminar conversación.</summary>
[Collection(ApiCollection.Name)]
public class DeleteConversationTests(ChatStreamApiFactory factory)
{
    private static readonly DateTimeOffset T0 = new(2026, 3, 1, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Tras_eliminar_no_aparece_en_el_listado_y_el_historial_devuelve_404()
    {
        var client = await factory.NewUserClientAsync();
        var kept = await client.CreateConversationAsync(new { title = "Se queda" });
        var deleted = await client.CreateConversationAsync(new { title = "Se borra" });
        await factory.AddMessagesAsync(
            ConversationsApi.UserMessage(deleted.Id, "Hola", T0),
            ConversationsApi.AssistantMessage(deleted.Id, "Respuesta", T0.AddSeconds(1), costUsd: 0.001m));

        var response = await client.DeleteAsync($"/api/conversations/{deleted.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal([kept.Id], (await client.ListConversationsAsync()).Items.Select(c => c.Id));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/conversations/{deleted.Id}")).StatusCode);
    }

    [Fact]
    public async Task Elimina_tambien_los_mensajes_y_sus_datos_de_consumo()
    {
        var client = await factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync();
        await factory.AddMessagesAsync(
            ConversationsApi.UserMessage(conversation.Id, "Hola", T0),
            ConversationsApi.AssistantMessage(conversation.Id, "Respuesta", T0.AddSeconds(1), costUsd: 0.002m));

        await client.DeleteAsync($"/api/conversations/{conversation.Id}");

        var remaining = await factory.WithDbAsync(db =>
            db.Messages.CountAsync(m => m.ConversationId == conversation.Id));
        Assert.Equal(0, remaining);
    }

    [Fact]
    public async Task Eliminar_dos_veces_o_una_inexistente_devuelve_404()
    {
        var client = await factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync();

        await client.DeleteAsync($"/api/conversations/{conversation.Id}");
        var second = await client.DeleteAsync($"/api/conversations/{conversation.Id}");
        var unknown = await client.DeleteAsync($"/api/conversations/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, second.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
    }
}
