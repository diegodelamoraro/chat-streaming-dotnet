using System.Collections.Concurrent;
using System.Net;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;

namespace ChatStream.Api.Tests.Infrastructure;

public enum FakeFailure
{
    None,
    /// <summary>Lanza un error antes de emitir ningún fragmento.</summary>
    BeforeFirstChunk,
    /// <summary>Emite el primer fragmento y luego lanza un error.</summary>
    AfterFirstChunk,
    /// <summary>Simula un 429 del proveedor tras agotar los reintentos.</summary>
    RateLimited,
}

/// <summary>
/// IChatClient determinista para los tests: no llama a ningún proveedor real ni gasta tokens.
/// Permite simular streaming lento, errores, límites de peticiones, rechazo y truncado.
/// </summary>
public sealed class FakeChatClient : IChatClient
{
    private readonly ConcurrentQueue<List<ChatMessage>> _requests = new();
    private readonly ConcurrentQueue<List<ChatMessage>> _responseRequests = new();

    public List<string> Chunks { get; set; } = [];
    public TimeSpan DelayBetweenChunks { get; set; }
    public FakeFailure Failure { get; set; }
    public ChatFinishReason? FinishReason { get; set; }
    public UsageDetails? Usage { get; set; }

    /// <summary>
    /// Reparte el uso en dos UsageContent (entrada con el primer fragmento, salida al final), como hacen
    /// algunos SDK en streaming. El total correcto es su suma.
    /// </summary>
    public bool SplitUsage { get; set; }

    /// <summary>Texto devuelto por las llamadas sin streaming (p. ej. generación de títulos).</summary>
    public string ResponseText { get; set; } = "";

    /// <summary>Si es true, las llamadas sin streaming (títulos) fallan; el streaming no se ve afectado.</summary>
    public bool ResponseFails { get; set; }

    /// <summary>Mensajes recibidos en cada llamada de streaming (respuestas del chat), en orden.</summary>
    public IReadOnlyList<List<ChatMessage>> Requests => [.. _requests];

    /// <summary>Mensajes recibidos en cada llamada sin streaming (generación de títulos), en orden.</summary>
    public IReadOnlyList<List<ChatMessage>> ResponseRequests => [.. _responseRequests];

    public FakeChatClient() => Reset();

    public void Reset()
    {
        _requests.Clear();
        _responseRequests.Clear();
        ResponseFails = false;
        Chunks = ["Hola", ", ", "¿en qué ", "puedo ayudarte?"];
        DelayBetweenChunks = TimeSpan.Zero;
        Failure = FakeFailure.None;
        SplitUsage = false;
        FinishReason = ChatFinishReason.Stop;
        Usage = new UsageDetails { InputTokenCount = 1200, OutputTokenCount = 300 };
        ResponseText = "Título generado";
    }

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        _responseRequests.Enqueue([.. messages]);
        if (ResponseFails)
            throw new InvalidOperationException("Fallo simulado del proveedor al generar el título");

        var response = new ChatResponse(new ChatMessage(ChatRole.Assistant, ResponseText))
        {
            FinishReason = FinishReason,
            Usage = Usage,
        };
        return Task.FromResult(response);
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        _requests.Enqueue([.. messages]);
        ThrowIfConfiguredBeforeStart();

        for (var i = 0; i < Chunks.Count; i++)
        {
            if (DelayBetweenChunks > TimeSpan.Zero)
                await Task.Delay(DelayBetweenChunks, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            var update = new ChatResponseUpdate(ChatRole.Assistant, Chunks[i]);
            if (i == 0 && SplitUsage && Usage is not null)
                update.Contents.Add(new UsageContent(new UsageDetails { InputTokenCount = Usage.InputTokenCount }));
            yield return update;

            if (i == 0 && Failure == FakeFailure.AfterFirstChunk)
                throw new InvalidOperationException("Fallo simulado del proveedor a mitad de respuesta");
        }

        var final = new ChatResponseUpdate { Role = ChatRole.Assistant, FinishReason = FinishReason };
        if (Usage is not null)
            final.Contents.Add(new UsageContent(SplitUsage
                ? new UsageDetails { OutputTokenCount = Usage.OutputTokenCount }
                : Usage));
        yield return final;
    }

    private void ThrowIfConfiguredBeforeStart()
    {
        switch (Failure)
        {
            case FakeFailure.BeforeFirstChunk:
                throw new InvalidOperationException("Fallo simulado del proveedor");
            case FakeFailure.RateLimited:
                throw new HttpRequestException("Too Many Requests", null, HttpStatusCode.TooManyRequests);
        }
    }

    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null;

    public void Dispose() { }
}
