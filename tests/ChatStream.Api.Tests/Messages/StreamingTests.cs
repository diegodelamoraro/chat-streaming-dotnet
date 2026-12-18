using System.Diagnostics;
using System.Net;
using ChatStream.Api.Data;
using ChatStream.Api.Features.Messages;
using ChatStream.Api.Tests.Infrastructure;

namespace ChatStream.Api.Tests.Messages;

/// <summary>
/// Tareas 6.3 y 6.4 — Requirements: Respuesta en streaming y Persistencia del historial.
/// </summary>
[Collection(ApiCollection.Name)]
public class StreamingTests
{
    private readonly ChatStreamApiFactory _factory;

    public StreamingTests(ChatStreamApiFactory factory)
    {
        _factory = factory;
        factory.ChatClient.Reset();
    }

    [Fact]
    public async Task Emite_los_fragmentos_en_orden_y_un_unico_evento_final_con_el_id_del_mensaje()
    {
        var client = await _factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync();

        using var response = await client.SendMessageAsync(conversation.Id, "Hola");
        var events = await response.ReadAllEventsAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(["delta", "delta", "delta", "delta", "done"], events.Select(e => e.Type));
        Assert.Equal(_factory.ChatClient.Chunks, events.SkipLast(1).Select(e => e.As<DeltaEvent>().Text));

        var done = events[^1].As<DoneEvent>();
        Assert.Equal("completed", done.Status);
        var stored = await _factory.StoredMessagesAsync(conversation.Id);
        Assert.Equal(stored[1].Id, done.MessageId);
    }

    [Fact]
    public async Task Los_fragmentos_llegan_antes_de_que_termine_la_generacion()
    {
        var fake = _factory.ChatClient;
        fake.Chunks = ["uno ", "dos ", "tres ", "cuatro ", "cinco"];
        fake.DelayBetweenChunks = TimeSpan.FromMilliseconds(200);
        var client = await _factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync();

        using var response = await client.SendMessageAsync(conversation.Id, "Cuenta hasta cinco");
        var clock = Stopwatch.StartNew();
        TimeSpan? firstDelta = null;
        TimeSpan? end = null;
        await foreach (var e in response.ReadEventsAsync())
        {
            if (e.Type == "delta")
                firstDelta ??= clock.Elapsed;
            if (e.Type == "done")
                end = clock.Elapsed;
        }

        Assert.NotNull(firstDelta);
        Assert.NotNull(end);
        // Entre el primer fragmento y el final hay 4 esperas de 200 ms: si la respuesta se almacenara
        // en búfer, todo llegaría a la vez.
        Assert.True(end - firstDelta >= TimeSpan.FromMilliseconds(600),
            $"Primer fragmento a {firstDelta}, final a {end}: los fragmentos no llegaron de forma progresiva");
    }

    [Fact]
    public async Task Guarda_la_pregunta_y_la_respuesta_y_actualiza_la_ultima_actividad()
    {
        var client = await _factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync();
        var oldActivity = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        await _factory.SetLastActivityAsync(conversation.Id, oldActivity);

        await client.SendAndReadAllAsync(conversation.Id, "  ¿Qué tal?  ");

        // El historial persiste: se consulta de nuevo como tras recargar la página.
        var detail = await client.GetConversationAsync(conversation.Id);
        Assert.Equal(
            [
                (MessageRole.User, "¿Qué tal?", MessageStatus.Completed),
                (MessageRole.Assistant, "Hola, ¿en qué puedo ayudarte?", MessageStatus.Completed),
            ],
            detail.Messages.Select(m => (m.Role, m.Content, m.Status)));
        Assert.Equal(ChatStreamApiFactory.DefaultModelId, detail.Messages[1].ModelId);
        Assert.True(detail.Conversation.LastActivityAt > oldActivity);
    }

    [Fact]
    public async Task Varias_rondas_quedan_en_orden_cronologico()
    {
        var client = await _factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync();

        await client.SendAndReadAllAsync(conversation.Id, "Primera");
        await client.SendAndReadAllAsync(conversation.Id, "Segunda");

        var detail = await client.GetConversationAsync(conversation.Id);
        Assert.Equal(
            [MessageRole.User, MessageRole.Assistant, MessageRole.User, MessageRole.Assistant],
            detail.Messages.Select(m => m.Role));
        Assert.Equal(["Primera", "Segunda"], detail.Messages.Where(m => m.Role == MessageRole.User).Select(m => m.Content));
    }

    [Fact]
    public async Task Usa_el_modelo_de_la_conversacion()
    {
        var client = await _factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync(new { modelId = ChatStreamApiFactory.OtherModelId });

        await client.SendAndReadAllAsync(conversation.Id, "Hola");

        var stored = await _factory.StoredMessagesAsync(conversation.Id);
        Assert.Equal(ChatStreamApiFactory.OtherModelId, stored[1].ModelId);
    }

    [Fact]
    public async Task Si_el_modelo_de_la_conversacion_ya_no_esta_habilitado_usa_el_modelo_por_defecto()
    {
        var client = await _factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync();
        await _factory.WithDbAsync(async db =>
        {
            var c = await db.Conversations.FindAsync(conversation.Id);
            c!.ModelId = ChatStreamApiFactory.DisabledModelId;
            await db.SaveChangesAsync();
        });

        var events = await client.SendAndReadAllAsync(conversation.Id, "Hola");

        Assert.Equal("done", events[^1].Type);
        var stored = await _factory.StoredMessagesAsync(conversation.Id);
        Assert.Equal(ChatStreamApiFactory.DefaultModelId, stored[1].ModelId);
    }
}
