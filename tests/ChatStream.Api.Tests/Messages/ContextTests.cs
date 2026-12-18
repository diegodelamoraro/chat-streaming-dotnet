using ChatStream.Api.Data;
using ChatStream.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ChatStream.Api.Tests.Messages;

/// <summary>Tarea 6.2 — Requirement: Contexto de la conversación (design.md, decisión 7).</summary>
[Collection(ApiCollection.Name)]
public class ContextTests
{
    private static readonly DateTimeOffset T0 = new(2026, 5, 1, 9, 0, 0, TimeSpan.Zero);
    private readonly ChatStreamApiFactory _factory;

    public ContextTests(ChatStreamApiFactory factory)
    {
        _factory = factory;
        factory.ChatClient.Reset();
    }

    [Fact]
    public async Task Envia_instrucciones_del_sistema_e_historial_valido_y_excluye_cancelados_erroneos_y_rechazados()
    {
        var client = await _factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync();
        await _factory.AddMessagesAsync(
            ConversationsApi.UserMessage(conversation.Id, "Me llamo Ana", T0),
            ConversationsApi.AssistantMessage(conversation.Id, "Encantado, Ana", T0.AddSeconds(1)),
            ConversationsApi.UserMessage(conversation.Id, "Cuéntame algo", T0.AddSeconds(2)),
            ConversationsApi.AssistantMessage(conversation.Id, "Parcial detenido", T0.AddSeconds(3), MessageStatus.Cancelled),
            ConversationsApi.AssistantMessage(conversation.Id, "Parcial con error", T0.AddSeconds(4), MessageStatus.Error),
            ConversationsApi.AssistantMessage(conversation.Id, "", T0.AddSeconds(5), MessageStatus.Rejected),
            ConversationsApi.AssistantMessage(conversation.Id, "Respuesta cortada", T0.AddSeconds(6), MessageStatus.Truncated));

        await client.SendAndReadAllAsync(conversation.Id, "  ¿Cómo me llamo?  ");

        var sent = Assert.Single(_factory.ChatClient.Requests);
        var systemPrompt = _factory.Services.GetRequiredService<IConfiguration>()["Llm:SystemPrompt"]!;
        Assert.Equal(
            [
                (ChatRole.System, systemPrompt),
                (ChatRole.User, "Me llamo Ana"),
                (ChatRole.Assistant, "Encantado, Ana"),
                (ChatRole.User, "Cuéntame algo"),
                (ChatRole.Assistant, "Respuesta cortada"),
                (ChatRole.User, "¿Cómo me llamo?"),
            ],
            sent.Select(m => (m.Role, m.Text)));
    }

    [Fact]
    public async Task El_historial_se_acota_a_los_mensajes_mas_recientes_segun_MaxHistoryMessages()
    {
        await using var app = _factory.WithWebHostBuilder(b => b.UseSetting("Llm:MaxHistoryMessages", "2"));
        var client = app.CreateClient();
        client.WithToken((await AuthApi.RegisterAndLoginAsync(client)).AccessToken);
        var conversation = await client.CreateConversationAsync();
        await _factory.AddMessagesAsync(
            ConversationsApi.UserMessage(conversation.Id, "Uno", T0),
            ConversationsApi.AssistantMessage(conversation.Id, "Dos", T0.AddSeconds(1)),
            ConversationsApi.UserMessage(conversation.Id, "Tres", T0.AddSeconds(2)),
            ConversationsApi.AssistantMessage(conversation.Id, "Cuatro", T0.AddSeconds(3)));

        await client.SendAndReadAllAsync(conversation.Id, "Cinco");

        var sent = Assert.Single(_factory.ChatClient.Requests);
        Assert.Equal(["Tres", "Cuatro", "Cinco"], sent.Skip(1).Select(m => m.Text));
        Assert.Equal(ChatRole.System, sent[0].Role);
    }

    [Fact]
    public async Task Una_conversacion_nueva_envia_solo_las_instrucciones_y_el_mensaje()
    {
        var client = await _factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync();

        await client.SendAndReadAllAsync(conversation.Id, "Hola");

        var sent = Assert.Single(_factory.ChatClient.Requests);
        Assert.Equal([ChatRole.System, ChatRole.User], sent.Select(m => m.Role));
        Assert.Equal("Hola", sent[1].Text);
    }
}
