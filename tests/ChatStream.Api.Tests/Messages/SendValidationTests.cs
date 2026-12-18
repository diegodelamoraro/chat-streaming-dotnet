using System.Net;
using System.Net.Http.Json;
using ChatStream.Api.Data;
using ChatStream.Api.Features.Messages;
using ChatStream.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace ChatStream.Api.Tests.Messages;

/// <summary>Tarea 6.1 — Requirements: Enviar mensaje y Un solo envío en curso por conversación.</summary>
[Collection(ApiCollection.Name)]
public class SendValidationTests
{
    private readonly ChatStreamApiFactory _factory;

    public SendValidationTests(ChatStreamApiFactory factory)
    {
        _factory = factory;
        factory.ChatClient.Reset();
    }

    public static TheoryData<string?> InvalidContents =>
        [null, "", "   ", "\n\t ", new string('a', MessagesEndpoints.MaxContentLength + 1)];

    [Theory]
    [MemberData(nameof(InvalidContents))]
    public async Task Un_mensaje_vacio_o_demasiado_largo_devuelve_400_sin_llamar_al_modelo_ni_guardar(string? content)
    {
        var client = await _factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync();

        using var response = await client.SendMessageAsync(conversation.Id, content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.Contains("content", problem!.Errors.Keys);
        Assert.Empty(await _factory.StoredMessagesAsync(conversation.Id));
        Assert.Empty(_factory.ChatClient.Requests);
    }

    [Fact]
    public async Task Un_mensaje_de_8000_caracteres_tras_recortar_se_acepta()
    {
        var client = await _factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync();
        var content = new string('a', MessagesEndpoints.MaxContentLength);

        using var response = await client.SendMessageAsync(conversation.Id, $"  {content}  ");
        await response.ReadAllEventsAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(content, (await _factory.StoredMessagesAsync(conversation.Id))[0].Content);
    }

    [Fact]
    public async Task Una_conversacion_inexistente_devuelve_404()
    {
        var client = await _factory.NewUserClientAsync();

        using var response = await client.SendMessageAsync(Guid.NewGuid(), "Hola");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(_factory.ChatClient.Requests);
    }

    [Fact]
    public async Task Con_una_respuesta_en_curso_devuelve_409_sin_guardar_ni_llamar_al_modelo()
    {
        var client = await _factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync();
        await _factory.AddMessagesAsync(ConversationsApi.AssistantMessage(
            conversation.Id, "", DateTimeOffset.UtcNow, MessageStatus.Generating));

        using var response = await client.SendMessageAsync(conversation.Id, "Hola");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Single(await _factory.StoredMessagesAsync(conversation.Id));
        Assert.Empty(_factory.ChatClient.Requests);
    }

    [Fact]
    public async Task Un_segundo_envio_mientras_se_genera_el_primero_devuelve_409()
    {
        var fake = _factory.ChatClient;
        fake.Chunks = [.. Enumerable.Range(1, 50).Select(i => $"palabra{i} ")];
        fake.DelayBetweenChunks = TimeSpan.FromMilliseconds(100);
        var client = await _factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync();

        using var first = await client.SendMessageAsync(conversation.Id, "Primera");
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        using var second = await client.SendMessageAsync(conversation.Id, "Segunda");

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Single(fake.Requests);
        Assert.DoesNotContain(await _factory.StoredMessagesAsync(conversation.Id), m => m.Content == "Segunda");

        first.Dispose(); // Cancela la primera para no dejarla generando.
        await _factory.WaitForFinalAssistantMessageAsync(conversation.Id);
    }

    [Fact]
    public async Task Otra_conversacion_del_mismo_usuario_no_queda_bloqueada()
    {
        var client = await _factory.NewUserClientAsync();
        var busy = await client.CreateConversationAsync();
        var free = await client.CreateConversationAsync();
        await _factory.AddMessagesAsync(ConversationsApi.AssistantMessage(
            busy.Id, "", DateTimeOffset.UtcNow, MessageStatus.Generating));

        using var response = await client.SendMessageAsync(free.Id, "Hola");
        await response.ReadAllEventsAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
