using System.Net;
using ChatStream.Api.Features.Conversations;
using ChatStream.Api.Tests.Infrastructure;

namespace ChatStream.Api.Tests.Conversations;

/// <summary>Tarea 5.2 — Requirement: Listar conversaciones.</summary>
[Collection(ApiCollection.Name)]
public class ListConversationsTests(ChatStreamApiFactory factory)
{
    private static readonly DateTimeOffset BaseTime = new(2026, 1, 10, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Devuelve_solo_las_del_usuario_ordenadas_por_ultima_actividad_con_coste_acumulado()
    {
        var client = await factory.NewUserClientAsync();
        var older = await client.CreateConversationAsync(new { title = "Antigua" });
        var newest = await client.CreateConversationAsync(new { title = "Reciente" });
        var middle = await client.CreateConversationAsync(new { title = "Intermedia", modelId = ChatStreamApiFactory.OtherModelId });
        await factory.SetLastActivityAsync(older.Id, BaseTime);
        await factory.SetLastActivityAsync(middle.Id, BaseTime.AddHours(1));
        await factory.SetLastActivityAsync(newest.Id, BaseTime.AddHours(2));

        await factory.AddMessagesAsync(
            ConversationsApi.UserMessage(middle.Id, "Hola", BaseTime),
            ConversationsApi.AssistantMessage(middle.Id, "Respuesta 1", BaseTime.AddSeconds(1), costUsd: 0.001200m),
            ConversationsApi.AssistantMessage(middle.Id, "Respuesta 2", BaseTime.AddSeconds(2), costUsd: 0.002300m),
            ConversationsApi.AssistantMessage(middle.Id, "Cancelada", BaseTime.AddSeconds(3),
                Api.Data.MessageStatus.Cancelled, costUsd: null));

        // Conversación de otro usuario con actividad más reciente: no debe aparecer.
        var other = await factory.NewUserClientAsync();
        var foreign = await other.CreateConversationAsync();
        await factory.SetLastActivityAsync(foreign.Id, BaseTime.AddHours(5));

        var page = await client.ListConversationsAsync();

        Assert.Equal([newest.Id, middle.Id, older.Id], page.Items.Select(c => c.Id));
        Assert.False(page.HasMore);

        var item = page.Items[1];
        Assert.Equal("Intermedia", item.Title);
        Assert.Equal(ChatStreamApiFactory.OtherModelId, item.ModelId);
        Assert.Equal(BaseTime.AddHours(1), item.LastActivityAt);
        Assert.Equal(0.003500m, item.CostUsd);
        Assert.Equal(0m, page.Items[0].CostUsd);
    }

    [Fact]
    public async Task Pagina_e_indica_si_hay_mas_paginas()
    {
        var client = await factory.NewUserClientAsync();
        var ids = new List<Guid>();
        for (var i = 0; i < 5; i++)
        {
            var conversation = await client.CreateConversationAsync(new { title = $"Conversación {i}" });
            await factory.SetLastActivityAsync(conversation.Id, BaseTime.AddMinutes(i));
            ids.Add(conversation.Id);
        }
        ids.Reverse(); // La más reciente primero.

        var page1 = await client.ListConversationsAsync("?page=1&pageSize=2");
        var page2 = await client.ListConversationsAsync("?page=2&pageSize=2");
        var page3 = await client.ListConversationsAsync("?page=3&pageSize=2");
        var page4 = await client.ListConversationsAsync("?page=4&pageSize=2");

        Assert.True(page1.HasMore);
        Assert.True(page2.HasMore);
        Assert.False(page3.HasMore);
        Assert.Single(page3.Items);
        Assert.Empty(page4.Items);
        Assert.False(page4.HasMore);
        Assert.Equal(ids, page1.Items.Concat(page2.Items).Concat(page3.Items).Select(c => c.Id));
        Assert.Equal((2, 2), (page2.Page, page2.PageSize));
    }

    [Fact]
    public async Task El_tamano_de_pagina_por_defecto_no_supera_el_maximo()
    {
        var client = await factory.NewUserClientAsync();

        var page = await client.ListConversationsAsync();

        Assert.Equal(1, page.Page);
        Assert.InRange(page.PageSize, 1, ConversationsEndpoints.MaxPageSize);
    }

    [Theory]
    [InlineData("?pageSize=51")]
    [InlineData("?pageSize=0")]
    [InlineData("?page=0")]
    [InlineData("?page=-1")]
    public async Task Parametros_de_paginacion_fuera_de_rango_devuelven_400(string query)
    {
        var client = await factory.NewUserClientAsync();

        var response = await client.GetAsync($"/api/conversations{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Admite_el_tamano_de_pagina_maximo()
    {
        var client = await factory.NewUserClientAsync();

        var page = await client.ListConversationsAsync($"?pageSize={ConversationsEndpoints.MaxPageSize}");

        Assert.Equal(ConversationsEndpoints.MaxPageSize, page.PageSize);
    }
}
