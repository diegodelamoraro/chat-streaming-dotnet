using System.Net.Http.Json;
using ChatStream.Api.Data;
using ChatStream.Api.Features.Messages;
using ChatStream.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.AI;

namespace ChatStream.Api.Tests.Usage;

/// <summary>
/// Tareas 7.1, 7.2, 7.3 y 7.5 — Requirements: Registro de tokens por respuesta, Cálculo de coste,
/// Coste acumulado por conversación y Cambio de precios posterior.
/// El modelo por defecto de los tests cuesta 2 $ / 10 $ por millón y el cliente falso informa 1 200 / 300 tokens.
/// </summary>
[Collection(ApiCollection.Name)]
public class MessageUsageTests
{
    private const decimal ExpectedCost = 0.005400m;
    private readonly ChatStreamApiFactory _factory;

    public MessageUsageTests(ChatStreamApiFactory factory)
    {
        _factory = factory;
        factory.ChatClient.Reset();
    }

    [Fact]
    public async Task Respuesta_completada_guarda_tokens_modelo_y_coste_y_los_envia_en_el_evento_final()
    {
        var (conversationId, events) = await SendAsync();

        var done = events[^1].As<DoneEvent>();
        Assert.Equal((1_200, 300, ExpectedCost), (done.InputTokens, done.OutputTokens, done.CostUsd));

        var message = (await _factory.StoredMessagesAsync(conversationId))[1];
        Assert.Equal((1_200, 300, ExpectedCost), (message.InputTokens, message.OutputTokens, message.CostUsd));
        Assert.Equal(ChatStreamApiFactory.DefaultModelId, message.ModelId);
    }

    [Fact]
    public async Task Usa_los_precios_del_modelo_de_la_conversacion()
    {
        var client = await _factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync(new { modelId = ChatStreamApiFactory.OtherModelId });

        var events = await client.SendAndReadAllAsync(conversation.Id, "Hola");

        // Otro modelo de test: 4 $ / 20 $ por millón → el doble.
        Assert.Equal(0.010800m, events[^1].As<DoneEvent>().CostUsd);
    }

    [Fact]
    public async Task Suma_el_uso_que_el_proveedor_reparte_en_varias_actualizaciones()
    {
        _factory.ChatClient.SplitUsage = true;

        var (_, events) = await SendAsync();

        var done = events[^1].As<DoneEvent>();
        Assert.Equal((1_200, 300, ExpectedCost), (done.InputTokens, done.OutputTokens, done.CostUsd));
    }

    [Fact]
    public async Task Si_el_proveedor_no_informa_del_uso_se_guarda_como_desconocido()
    {
        _factory.ChatClient.Usage = null;

        var (conversationId, events) = await SendAsync();

        var done = events[^1].As<DoneEvent>();
        Assert.Equal("completed", done.Status);
        Assert.Equal((null, null, null), (done.InputTokens, done.OutputTokens, done.CostUsd));
        var message = (await _factory.StoredMessagesAsync(conversationId))[1];
        Assert.Equal((null, null, null), (message.InputTokens, message.OutputTokens, message.CostUsd));
    }

    [Fact]
    public async Task Una_respuesta_truncada_tambien_registra_su_consumo()
    {
        _factory.ChatClient.FinishReason = ChatFinishReason.Length;

        var (conversationId, _) = await SendAsync();

        var message = (await _factory.StoredMessagesAsync(conversationId))[1];
        Assert.Equal(MessageStatus.Truncated, message.Status);
        Assert.Equal(ExpectedCost, message.CostUsd);
    }

    [Fact]
    public async Task Una_respuesta_cancelada_se_guarda_con_consumo_desconocido_y_no_suma_coste()
    {
        _factory.ChatClient.Chunks = [.. Enumerable.Range(1, 40).Select(i => $"[{i}]")];
        _factory.ChatClient.DelayBetweenChunks = TimeSpan.FromMilliseconds(50);
        var client = await _factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync();

        using (var response = await client.SendMessageAsync(conversation.Id, "Hola"))
        {
            await foreach (var _ in response.ReadEventsAsync())
                break; // Primer fragmento y desconexión.
        }
        var message = await _factory.WaitForFinalAssistantMessageAsync(conversation.Id);

        Assert.Equal(MessageStatus.Cancelled, message.Status);
        Assert.Equal((null, null, null), (message.InputTokens, message.OutputTokens, message.CostUsd));
        Assert.Equal(0m, (await client.GetConversationAsync(conversation.Id)).Conversation.CostUsd);
    }

    [Fact]
    public async Task Una_respuesta_con_error_se_guarda_con_consumo_desconocido()
    {
        _factory.ChatClient.Failure = FakeFailure.AfterFirstChunk;

        var (conversationId, _) = await SendAsync();

        var message = await _factory.WaitForFinalAssistantMessageAsync(conversationId);
        Assert.Equal(MessageStatus.Error, message.Status);
        Assert.Equal((null, null, null), (message.InputTokens, message.OutputTokens, message.CostUsd));
    }

    [Fact]
    public async Task El_detalle_y_el_listado_muestran_el_consumo_acumulado_tras_dos_respuestas()
    {
        var client = await _factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync();

        await client.SendAndReadAllAsync(conversation.Id, "Primera");
        var afterFirst = (await client.GetConversationAsync(conversation.Id)).Conversation;
        await client.SendAndReadAllAsync(conversation.Id, "Segunda");

        Assert.Equal((1_200L, 300L, ExpectedCost), (afterFirst.InputTokens, afterFirst.OutputTokens, afterFirst.CostUsd));

        var detail = (await client.GetConversationAsync(conversation.Id)).Conversation;
        Assert.Equal((2_400L, 600L, 0.010800m), (detail.InputTokens, detail.OutputTokens, detail.CostUsd));

        var listed = Assert.Single((await client.ListConversationsAsync()).Items);
        Assert.Equal((2_400L, 600L, 0.010800m), (listed.InputTokens, listed.OutputTokens, listed.CostUsd));
    }

    [Fact]
    public async Task Cambiar_los_precios_en_la_configuracion_no_altera_el_coste_de_mensajes_ya_guardados()
    {
        var email = AuthApi.NewEmail();
        var client = _factory.CreateClient();
        client.WithToken((await AuthApi.RegisterAndLoginAsync(client, email)).AccessToken);
        var conversation = await client.CreateConversationAsync();
        await client.SendAndReadAllAsync(conversation.Id, "Con los precios antiguos");

        // El operador duplica los precios del modelo y reinicia la API.
        await using var repriced = _factory.WithWebHostBuilder(b => b
            .UseSetting($"Llm:Models:{ChatStreamApiFactory.DefaultModelId}:InputPricePerMillion", "4")
            .UseSetting($"Llm:Models:{ChatStreamApiFactory.DefaultModelId}:OutputPricePerMillion", "20"));
        var after = repriced.CreateClient();
        var login = await AuthApi.LoginAsync(after, email);
        after.WithToken((await login.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken);

        var before = await after.GetConversationAsync(conversation.Id);
        Assert.Equal(ExpectedCost, before.Messages[1].CostUsd);
        Assert.Equal(ExpectedCost, before.Conversation.CostUsd);

        var events = await after.SendAndReadAllAsync(conversation.Id, "Con los precios nuevos");
        Assert.Equal(0.010800m, events[^1].As<DoneEvent>().CostUsd);

        var detail = await after.GetConversationAsync(conversation.Id);
        Assert.Equal([ExpectedCost, 0.010800m], detail.Messages.Where(m => m.Role == MessageRole.Assistant).Select(m => m.CostUsd));
        Assert.Equal(0.016200m, detail.Conversation.CostUsd);
    }

    private async Task<(Guid ConversationId, List<SseEvent> Events)> SendAsync()
    {
        var client = await _factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync();
        var events = await client.SendAndReadAllAsync(conversation.Id, "Hola");
        return (conversation.Id, events);
    }
}
