using System.Net;
using System.Net.Http.Json;
using ChatStream.Api.Features.Conversations;
using ChatStream.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace ChatStream.Api.Tests.Conversations;

/// <summary>Tarea 5.4 — Requirement: Renombrar conversación (y cambio de modelo).</summary>
[Collection(ApiCollection.Name)]
public class UpdateConversationTests(ChatStreamApiFactory factory)
{
    [Fact]
    public async Task Renombrar_con_un_titulo_valido_lo_guarda_recortado_y_lo_marca_como_personalizado()
    {
        var client = await factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync();

        var response = await client.PatchConversationAsync(conversation.Id, new { title = "  Plan de viaje  " });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = (await response.Content.ReadFromJsonAsync<ConversationDto>(ConversationsApi.Json))!;
        Assert.Equal("Plan de viaje", updated.Title);
        Assert.True(updated.TitleIsCustom);
        Assert.Equal(ChatStreamApiFactory.DefaultModelId, updated.ModelId);

        var stored = await client.GetConversationAsync(conversation.Id);
        Assert.Equal("Plan de viaje", stored.Conversation.Title);
        Assert.True(stored.Conversation.TitleIsCustom);
    }

    [Fact]
    public async Task Admite_un_titulo_de_exactamente_100_caracteres()
    {
        var client = await factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync();
        var title = new string('a', ConversationsEndpoints.MaxTitleLength);

        var response = await client.PatchConversationAsync(conversation.Id, new { title = $" {title} " });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(title, (await client.GetConversationAsync(conversation.Id)).Conversation.Title);
    }

    [Theory]
    [InlineData("")]
    [InlineData("    ")]
    [InlineData("\t\n")]
    public async Task Un_titulo_vacio_o_de_solo_espacios_se_rechaza(string title)
    {
        var client = await factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync(new { title = "Original" });

        var response = await client.PatchConversationAsync(conversation.Id, new { title });

        await AssertValidationErrorAsync(response, "title");
        Assert.Equal("Original", (await client.GetConversationAsync(conversation.Id)).Conversation.Title);
    }

    [Fact]
    public async Task Un_titulo_de_mas_de_100_caracteres_se_rechaza()
    {
        var client = await factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync(new { title = "Original" });

        var response = await client.PatchConversationAsync(conversation.Id,
            new { title = new string('a', ConversationsEndpoints.MaxTitleLength + 1) });

        await AssertValidationErrorAsync(response, "title");
        Assert.Equal("Original", (await client.GetConversationAsync(conversation.Id)).Conversation.Title);
    }

    [Fact]
    public async Task Cambiar_de_modelo_a_uno_habilitado_lo_guarda_sin_tocar_el_titulo()
    {
        var client = await factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync();

        var response = await client.PatchConversationAsync(conversation.Id, new { modelId = ChatStreamApiFactory.OtherModelId });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var stored = (await client.GetConversationAsync(conversation.Id)).Conversation;
        Assert.Equal(ChatStreamApiFactory.OtherModelId, stored.ModelId);
        Assert.Equal(Api.Data.Conversation.DefaultTitle, stored.Title);
        Assert.False(stored.TitleIsCustom);
    }

    [Theory]
    [InlineData(ChatStreamApiFactory.DisabledModelId)]
    [InlineData("modelo-que-no-existe")]
    public async Task Cambiar_a_un_modelo_no_habilitado_se_rechaza(string modelId)
    {
        var client = await factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync();

        var response = await client.PatchConversationAsync(conversation.Id, new { modelId });

        await AssertValidationErrorAsync(response, "modelId");
        Assert.Equal(ChatStreamApiFactory.DefaultModelId, (await client.GetConversationAsync(conversation.Id)).Conversation.ModelId);
    }

    [Fact]
    public async Task Si_un_campo_es_invalido_no_se_aplica_ninguno()
    {
        var client = await factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync(new { title = "Original" });

        var response = await client.PatchConversationAsync(conversation.Id,
            new { title = "Nuevo", modelId = "modelo-que-no-existe" });

        await AssertValidationErrorAsync(response, "modelId");
        Assert.Equal("Original", (await client.GetConversationAsync(conversation.Id)).Conversation.Title);
    }

    [Fact]
    public async Task Una_peticion_sin_cambios_se_rechaza()
    {
        var client = await factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync();

        var response = await client.PatchConversationAsync(conversation.Id, new { });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Una_conversacion_inexistente_devuelve_404()
    {
        var client = await factory.NewUserClientAsync();

        var response = await client.PatchConversationAsync(Guid.NewGuid(), new { title = "Da igual" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static async Task AssertValidationErrorAsync(HttpResponseMessage response, string field)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.Contains(field, problem!.Errors.Keys);
    }
}
