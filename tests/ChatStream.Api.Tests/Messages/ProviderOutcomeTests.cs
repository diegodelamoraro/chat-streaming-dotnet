using System.Net;
using ChatStream.Api.Data;
using ChatStream.Api.Features.Messages;
using ChatStream.Api.Tests.Infrastructure;
using Microsoft.Extensions.AI;

namespace ChatStream.Api.Tests.Messages;

/// <summary>
/// Tarea 6.6 — Requirements: Errores del proveedor de IA, Rechazo del modelo y Respuesta truncada.
/// </summary>
[Collection(ApiCollection.Name)]
public class ProviderOutcomeTests
{
    private readonly ChatStreamApiFactory _factory;

    public ProviderOutcomeTests(ChatStreamApiFactory factory)
    {
        _factory = factory;
        factory.ChatClient.Reset();
    }

    [Fact]
    public async Task Fallo_a_mitad_de_respuesta_envia_error_y_guarda_el_parcial_con_estado_error()
    {
        _factory.ChatClient.Failure = FakeFailure.AfterFirstChunk;
        var (conversationId, events) = await SendAsync();

        Assert.Equal(["delta", "error"], events.Select(e => e.Type));
        Assert.Equal("Hola", events[0].As<DeltaEvent>().Text);
        var error = events[1].As<ErrorEvent>();
        Assert.Equal(ProviderErrors.GenericErrorMessage, error.Message);
        AssertNoInternalDetails(events);

        var message = await _factory.WaitForFinalAssistantMessageAsync(conversationId);
        Assert.Equal(error.MessageId, message.Id);
        Assert.Equal(MessageStatus.Error, message.Status);
        Assert.Equal("Hola", message.Content);
    }

    [Fact]
    public async Task Fallo_antes_del_primer_fragmento_envia_error_y_guarda_el_mensaje_vacio_con_estado_error()
    {
        _factory.ChatClient.Failure = FakeFailure.BeforeFirstChunk;
        var (conversationId, events) = await SendAsync();

        Assert.Equal(["error"], events.Select(e => e.Type));
        AssertNoInternalDetails(events);
        var message = await _factory.WaitForFinalAssistantMessageAsync(conversationId);
        Assert.Equal(MessageStatus.Error, message.Status);
        Assert.Equal("", message.Content);
    }

    [Fact]
    public async Task Limite_de_peticiones_del_proveedor_pide_intentarlo_en_unos_momentos()
    {
        _factory.ChatClient.Failure = FakeFailure.RateLimited;
        var (conversationId, events) = await SendAsync();

        var error = Assert.Single(events, e => e.Type == "error").As<ErrorEvent>();
        Assert.Equal(ProviderErrors.RateLimitedMessage, error.Message);
        Assert.Contains("en unos momentos", error.Message);
        AssertNoInternalDetails(events);
        Assert.Equal(MessageStatus.Error, (await _factory.WaitForFinalAssistantMessageAsync(conversationId)).Status);
    }

    [Fact]
    public async Task Rechazo_del_modelo_avisa_en_el_evento_final_y_guarda_estado_rechazado()
    {
        _factory.ChatClient.FinishReason = ChatFinishReason.ContentFilter;
        _factory.ChatClient.Chunks = [];
        var (conversationId, events) = await SendAsync();

        var done = Assert.Single(events).As<DoneEvent>();
        Assert.Equal("rejected", done.Status);
        Assert.Equal(MessageStatus.Rejected, (await _factory.WaitForFinalAssistantMessageAsync(conversationId)).Status);
    }

    [Fact]
    public async Task Truncado_por_longitud_lo_indica_en_el_evento_final_y_guarda_estado_truncado()
    {
        _factory.ChatClient.FinishReason = ChatFinishReason.Length;
        var (conversationId, events) = await SendAsync();

        Assert.Equal("done", events[^1].Type);
        Assert.Equal("truncated", events[^1].As<DoneEvent>().Status);
        var message = await _factory.WaitForFinalAssistantMessageAsync(conversationId);
        Assert.Equal(MessageStatus.Truncated, message.Status);
        Assert.Equal("Hola, ¿en qué puedo ayudarte?", message.Content);
    }

    [Fact]
    public async Task Tras_un_error_el_dueno_puede_volver_a_enviar()
    {
        var client = await _factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync();
        _factory.ChatClient.Failure = FakeFailure.AfterFirstChunk;
        await client.SendAndReadAllAsync(conversation.Id, "Primera");

        _factory.ChatClient.Reset();
        var events = await client.SendAndReadAllAsync(conversation.Id, "Segunda");

        Assert.Equal("completed", events[^1].As<DoneEvent>().Status);
    }

    private async Task<(Guid ConversationId, List<SseEvent> Events)> SendAsync()
    {
        var client = await _factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync();
        var events = await client.SendAndReadAllAsync(conversation.Id, "Hola");
        return (conversation.Id, events);
    }

    private static void AssertNoInternalDetails(IEnumerable<SseEvent> events)
    {
        foreach (var e in events)
        {
            Assert.DoesNotContain("simulado", e.Data, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Exception", e.Data);
            Assert.DoesNotContain("Too Many Requests", e.Data);
        }
    }
}

/// <summary>Tarea 6.6 — Detección del 429 de cada SDK sin depender de sus tipos.</summary>
public class ProviderErrorsTests
{
    [Fact]
    public void Detecta_HttpRequestException_429() =>
        Assert.True(ProviderErrors.IsRateLimited(new HttpRequestException("x", null, HttpStatusCode.TooManyRequests)));

    [Fact]
    public void Detecta_una_excepcion_con_Status_429_como_ClientResultException() =>
        Assert.True(ProviderErrors.IsRateLimited(new StatusException(429)));

    [Fact]
    public void Detecta_un_tipo_de_rate_limit_como_AnthropicRateLimitException() =>
        Assert.True(ProviderErrors.IsRateLimited(new FakeRateLimitException()));

    [Fact]
    public void Detecta_el_429_en_una_excepcion_interna() =>
        Assert.True(ProviderErrors.IsRateLimited(new InvalidOperationException("envoltorio", new StatusException(429))));

    [Fact]
    public void No_confunde_otros_errores_con_un_429()
    {
        Assert.False(ProviderErrors.IsRateLimited(new StatusException(500)));
        Assert.False(ProviderErrors.IsRateLimited(new HttpRequestException("x", null, HttpStatusCode.BadGateway)));
        Assert.False(ProviderErrors.IsRateLimited(new InvalidOperationException()));
        Assert.Equal(ProviderErrors.GenericErrorMessage, ProviderErrors.UserMessageFor(new TimeoutException()));
    }

    [Fact]
    public void Traduce_el_motivo_de_finalizacion_a_estado()
    {
        Assert.Equal(MessageStatus.Completed, ProviderErrors.StatusFor(ChatFinishReason.Stop));
        Assert.Equal(MessageStatus.Completed, ProviderErrors.StatusFor(null));
        Assert.Equal(MessageStatus.Truncated, ProviderErrors.StatusFor(ChatFinishReason.Length));
        Assert.Equal(MessageStatus.Rejected, ProviderErrors.StatusFor(ChatFinishReason.ContentFilter));
    }

    private sealed class StatusException(int status) : Exception("x")
    {
        public int Status { get; } = status;
    }

    private sealed class FakeRateLimitException : Exception;
}
