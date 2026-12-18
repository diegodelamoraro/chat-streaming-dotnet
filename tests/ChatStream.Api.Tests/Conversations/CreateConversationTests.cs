using System.Net;
using System.Net.Http.Json;
using ChatStream.Api.Data;
using ChatStream.Api.Features.Conversations;
using ChatStream.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace ChatStream.Api.Tests.Conversations;

/// <summary>Tarea 5.1 — Requirement: Crear conversación.</summary>
[Collection(ApiCollection.Name)]
public class CreateConversationTests(ChatStreamApiFactory factory)
{
    [Fact]
    public async Task Crear_sin_titulo_ni_modelo_usa_los_valores_por_defecto()
    {
        var client = await factory.NewUserClientAsync();
        var before = DateTimeOffset.UtcNow;

        var response = await client.PostAsJsonAsync("/api/conversations", new { });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var conversation = (await response.Content.ReadFromJsonAsync<ConversationDto>(ConversationsApi.Json))!;
        Assert.NotEqual(Guid.Empty, conversation.Id);
        Assert.Equal($"/api/conversations/{conversation.Id}", response.Headers.Location?.OriginalString);
        Assert.Equal(Conversation.DefaultTitle, conversation.Title);
        Assert.Equal("Nueva conversación", conversation.Title);
        Assert.False(conversation.TitleIsCustom);
        Assert.Equal(ChatStreamApiFactory.DefaultModelId, conversation.ModelId);
        Assert.InRange(conversation.CreatedAt, before.AddSeconds(-5), DateTimeOffset.UtcNow.AddSeconds(5));
        Assert.Equal(0m, conversation.CostUsd);
    }

    [Fact]
    public async Task Crear_sin_cuerpo_usa_los_valores_por_defecto()
    {
        var client = await factory.NewUserClientAsync();

        var response = await client.PostAsync("/api/conversations", content: null);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var conversation = (await response.Content.ReadFromJsonAsync<ConversationDto>(ConversationsApi.Json))!;
        Assert.Equal(Conversation.DefaultTitle, conversation.Title);
        Assert.Equal(ChatStreamApiFactory.DefaultModelId, conversation.ModelId);
    }

    [Fact]
    public async Task Crear_con_titulo_y_modelo_los_guarda_normalizados()
    {
        var client = await factory.NewUserClientAsync();

        var conversation = await client.CreateConversationAsync(new { title = "  Mi chat  ", modelId = "TEST-OTHER" });

        Assert.Equal("Mi chat", conversation.Title);
        Assert.True(conversation.TitleIsCustom);
        Assert.Equal(ChatStreamApiFactory.OtherModelId, conversation.ModelId);

        var stored = await client.GetConversationAsync(conversation.Id);
        Assert.Equal("Mi chat", stored.Conversation.Title);
        Assert.Equal(ChatStreamApiFactory.OtherModelId, stored.Conversation.ModelId);
    }

    [Theory]
    [InlineData(ChatStreamApiFactory.DisabledModelId)]
    [InlineData("modelo-que-no-existe")]
    public async Task Crear_con_un_modelo_no_habilitado_devuelve_error_de_validacion(string modelId)
    {
        var client = await factory.NewUserClientAsync();

        var response = await client.PostAsJsonAsync("/api/conversations", new { modelId });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.Contains("modelId", problem!.Errors.Keys);
        Assert.Empty((await client.ListConversationsAsync()).Items);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Crear_con_un_titulo_vacio_devuelve_error_de_validacion(string title)
    {
        var client = await factory.NewUserClientAsync();

        var response = await client.PostAsJsonAsync("/api/conversations", new { title });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.Contains("title", problem!.Errors.Keys);
    }
}
