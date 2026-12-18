using System.Net;
using ChatStream.Api.Data;
using ChatStream.Api.Tests.Infrastructure;

namespace ChatStream.Api.Tests.Messages;

/// <summary>Tarea 6.5 — Requirement: Cancelación de la generación (design.md, decisión 5).</summary>
[Collection(ApiCollection.Name)]
public class CancellationTests
{
    private readonly ChatStreamApiFactory _factory;

    public CancellationTests(ChatStreamApiFactory factory)
    {
        _factory = factory;
        factory.ChatClient.Reset();
        factory.ChatClient.Chunks = [.. Enumerable.Range(1, 40).Select(i => $"[{i}]")];
        factory.ChatClient.DelayBetweenChunks = TimeSpan.FromMilliseconds(50);
    }

    [Fact]
    public async Task Al_abortar_a_mitad_guarda_el_texto_parcial_como_cancelado_y_deja_de_generar()
    {
        var client = await _factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync();
        var fullText = string.Concat(_factory.ChatClient.Chunks);

        var received = "";
        using (var cts = new CancellationTokenSource())
        using (var response = await client.SendMessageAsync(conversation.Id, "Cuenta hasta 40"))
        {
            var deltas = 0;
            try
            {
                await foreach (var e in response.ReadEventsAsync(cts.Token))
                {
                    received += e.As<Api.Features.Messages.DeltaEvent>().Text;
                    if (++deltas == 3)
                        await cts.CancelAsync(); // Equivale a pulsar "Detener" (AbortController en el navegador).
                }
            }
            catch (OperationCanceledException)
            {
            }
        } // Al liberar la respuesta se cierra la conexión → RequestAborted en el servidor.

        var message = await _factory.WaitForFinalAssistantMessageAsync(conversation.Id);

        Assert.Equal(MessageStatus.Cancelled, message.Status);
        Assert.StartsWith(received, message.Content);
        Assert.True(message.Content.Length < fullText.Length,
            $"Se guardó la respuesta completa ({message.Content.Length} caracteres): la generación no se detuvo");

        // La generación se detuvo: el texto guardado no sigue creciendo.
        await Task.Delay(300);
        var later = await _factory.WaitForFinalAssistantMessageAsync(conversation.Id);
        Assert.Equal(message.Content, later.Content);
    }

    [Fact]
    public async Task Tras_cancelar_la_conversacion_admite_un_nuevo_mensaje()
    {
        var client = await _factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync();

        using (var response = await client.SendMessageAsync(conversation.Id, "Primera"))
        {
            await foreach (var _ in response.ReadEventsAsync())
                break; // Primer fragmento y desconexión.
        }
        await _factory.WaitForFinalAssistantMessageAsync(conversation.Id);

        _factory.ChatClient.Reset();
        using var second = await client.SendMessageAsync(conversation.Id, "Segunda");
        var events = await second.ReadAllEventsAsync();

        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal("done", events[^1].Type);
    }
}
