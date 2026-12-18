using System.Net;
using System.Net.Http.Json;
using ChatStream.Api.Tests.Infrastructure;

namespace ChatStream.Api.Tests.Conversations;

/// <summary>Tarea 5.6 — Requirement: Aislamiento entre usuarios.</summary>
[Collection(ApiCollection.Name)]
public class ConversationIsolationTests(ChatStreamApiFactory factory)
{
    private static readonly DateTimeOffset T0 = new(2026, 4, 1, 9, 0, 0, TimeSpan.Zero);

    public static TheoryData<string> Operations => ["leer", "renombrar", "cambiar modelo", "eliminar", "escribir"];

    [Theory]
    [MemberData(nameof(Operations))]
    public async Task Una_conversacion_ajena_responde_404_igual_que_una_inexistente(string operation)
    {
        var owner = await factory.NewUserClientAsync();
        var conversation = await owner.CreateConversationAsync(new { title = "Privada" });
        await factory.AddMessagesAsync(ConversationsApi.UserMessage(conversation.Id, "Secreto", T0));
        var intruder = await factory.NewUserClientAsync();

        var foreign = await intruder.SendAsync(Request(operation, conversation.Id));
        var missing = await intruder.SendAsync(Request(operation, Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        Assert.Equal(missing.StatusCode, foreign.StatusCode);
        Assert.DoesNotContain("Privada", await foreign.Content.ReadAsStringAsync());
        Assert.DoesNotContain("Secreto", await foreign.Content.ReadAsStringAsync());

        // La conversación sigue intacta para su dueño.
        var detail = await owner.GetConversationAsync(conversation.Id);
        Assert.Equal("Privada", detail.Conversation.Title);
        Assert.Equal(ChatStreamApiFactory.DefaultModelId, detail.Conversation.ModelId);
        Assert.Equal(["Secreto"], detail.Messages.Select(m => m.Content));
    }

    [Fact]
    public async Task El_listado_no_incluye_conversaciones_ajenas()
    {
        var owner = await factory.NewUserClientAsync();
        await owner.CreateConversationAsync(new { title = "Privada" });
        var intruder = await factory.NewUserClientAsync();

        var page = await intruder.ListConversationsAsync();

        Assert.Empty(page.Items);
    }

    private static HttpRequestMessage Request(string operation, Guid id) => operation switch
    {
        "leer" => new(HttpMethod.Get, $"/api/conversations/{id}"),
        "renombrar" => new(HttpMethod.Patch, $"/api/conversations/{id}") { Content = JsonContent.Create(new { title = "Hackeada" }) },
        "cambiar modelo" => new(HttpMethod.Patch, $"/api/conversations/{id}")
        {
            Content = JsonContent.Create(new { modelId = ChatStreamApiFactory.OtherModelId }),
        },
        "eliminar" => new(HttpMethod.Delete, $"/api/conversations/{id}"),
        // El envío de mensajes llega en el grupo 6 (tarea 6.1), que añade su propio test de 404.
        "escribir" => new(HttpMethod.Post, $"/api/conversations/{id}/messages") { Content = JsonContent.Create(new { content = "Hola" }) },
        _ => throw new ArgumentOutOfRangeException(nameof(operation)),
    };
}
