using ChatStream.Api.Data;
using ChatStream.Api.Features.Titles;
using ChatStream.Api.Tests.Infrastructure;
using Microsoft.Extensions.AI;

namespace ChatStream.Api.Tests.Titles;

/// <summary>Tarea 8.1 — Requirement: Título automático (design.md, decisión 10).</summary>
[Collection(ApiCollection.Name)]
public class AutomaticTitleTests
{
    private readonly ChatStreamApiFactory _factory;
    private readonly FakeChatClient _fake;

    public AutomaticTitleTests(ChatStreamApiFactory factory)
    {
        _factory = factory;
        _fake = factory.ChatClient;
        _fake.Reset();
    }

    [Fact]
    public async Task Tras_la_primera_respuesta_completada_asigna_un_titulo_generado_por_el_modelo()
    {
        _fake.ResponseText = "Receta de paella valenciana";
        var client = await _factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync();

        var message = $"¿Cómo se hace una paella valenciana? ({Guid.NewGuid():N})";
        await client.SendAndReadAllAsync(conversation.Id, message);

        var title = await WaitForTitleChangeAsync(client, conversation.Id);
        Assert.Equal("Receta de paella valenciana", title);
        Assert.False((await client.GetConversationAsync(conversation.Id)).Conversation.TitleIsCustom);

        // El título se pide al modelo con el primer mensaje del usuario.
        var request = Assert.Single(TitleRequestsFor(message));
        Assert.Equal(ChatRole.System, request[0].Role);
    }

    [Fact]
    public async Task Un_titulo_generado_largo_se_limita_a_60_caracteres()
    {
        _fake.ResponseText = "\"Una explicación muy detallada sobre cómo preparar una paella valenciana tradicional.\"";
        var client = await _factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync();

        await client.SendAndReadAllAsync(conversation.Id, "Hola");

        var title = await WaitForTitleChangeAsync(client, conversation.Id);
        Assert.InRange(title.Length, 1, TitleGenerator.MaxLength);
        Assert.StartsWith("Una explicación muy detallada", title);
        Assert.DoesNotContain("\"", title);
    }

    [Fact]
    public async Task Si_el_modelo_falla_usa_el_primer_mensaje_truncado_a_60_caracteres()
    {
        _fake.ResponseFails = true;
        var message = "Necesito ayuda para planificar un viaje de dos semanas por el norte de España en otoño";
        var client = await _factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync();

        await client.SendAndReadAllAsync(conversation.Id, message);

        var title = await WaitForTitleChangeAsync(client, conversation.Id);
        Assert.InRange(title.Length, 1, TitleGenerator.MaxLength);
        Assert.EndsWith("…", title);
        Assert.StartsWith(title.TrimEnd('…'), message);
    }

    [Fact]
    public async Task Si_el_modelo_devuelve_un_titulo_vacio_usa_el_primer_mensaje()
    {
        _fake.ResponseText = "  \n ";
        var client = await _factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync();

        await client.SendAndReadAllAsync(conversation.Id, "  Dudas sobre   impuestos  ");

        Assert.Equal("Dudas sobre impuestos", await WaitForTitleChangeAsync(client, conversation.Id));
    }

    [Fact]
    public async Task Conserva_el_titulo_que_el_usuario_puso_antes_de_la_primera_respuesta()
    {
        var client = await _factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync();
        (await client.PatchConversationAsync(conversation.Id, new { title = "Mi título" })).EnsureSuccessStatusCode();
        var message = UniqueMessage();

        await client.SendAndReadAllAsync(conversation.Id, message);
        await SettleAsync();

        Assert.Equal("Mi título", (await client.GetConversationAsync(conversation.Id)).Conversation.Title);
        Assert.Empty(TitleRequestsFor(message));
    }

    [Fact]
    public async Task Conserva_el_titulo_indicado_al_crear_la_conversacion()
    {
        var client = await _factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync(new { title = "Puesto al crear" });
        var message = UniqueMessage();

        await client.SendAndReadAllAsync(conversation.Id, message);
        await SettleAsync();

        Assert.Equal("Puesto al crear", (await client.GetConversationAsync(conversation.Id)).Conversation.Title);
        Assert.Empty(TitleRequestsFor(message));
    }

    [Fact]
    public async Task Una_primera_respuesta_cancelada_no_genera_titulo_y_la_siguiente_completada_si()
    {
        _fake.Chunks = [.. Enumerable.Range(1, 40).Select(i => $"[{i}]")];
        _fake.DelayBetweenChunks = TimeSpan.FromMilliseconds(50);
        var client = await _factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync();

        var firstMessage = UniqueMessage();
        using (var response = await client.SendMessageAsync(conversation.Id, firstMessage))
        {
            await foreach (var _ in response.ReadEventsAsync())
                break;
        }
        await _factory.WaitForFinalAssistantMessageAsync(conversation.Id);
        await SettleAsync();
        Assert.Equal(Conversation.DefaultTitle, (await client.GetConversationAsync(conversation.Id)).Conversation.Title);

        _fake.Reset();
        _fake.ResponseText = "Título tras completar";
        await client.SendAndReadAllAsync(conversation.Id, "Segunda pregunta");

        Assert.Equal("Título tras completar", await WaitForTitleChangeAsync(client, conversation.Id));
        // El título sale del primer mensaje del usuario, aunque su respuesta se cancelara.
        Assert.Single(TitleRequestsFor(firstMessage));
    }

    [Fact]
    public async Task Solo_se_genera_una_vez()
    {
        _fake.ResponseText = "Primer título";
        var client = await _factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync();
        var message = UniqueMessage();
        await client.SendAndReadAllAsync(conversation.Id, message);
        await WaitForTitleChangeAsync(client, conversation.Id);

        _fake.ResponseText = "Otro título";
        await client.SendAndReadAllAsync(conversation.Id, "Sigo preguntando");
        await SettleAsync();

        Assert.Equal("Primer título", (await client.GetConversationAsync(conversation.Id)).Conversation.Title);
        Assert.Single(TitleRequestsFor(message));
    }

    [Fact]
    public async Task La_respuesta_no_espera_al_titulo()
    {
        // Si el título se generara dentro de la petición, un fallo del modelo de títulos rompería la respuesta.
        _fake.ResponseFails = true;
        var client = await _factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync();

        var events = await client.SendAndReadAllAsync(conversation.Id, "Hola");

        Assert.Equal("done", events[^1].Type);
    }

    private static async Task<string> WaitForTitleChangeAsync(HttpClient client, Guid conversationId)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (true)
        {
            var title = (await client.GetConversationAsync(conversationId)).Conversation.Title;
            if (title != Conversation.DefaultTitle)
                return title;
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException("La conversación sigue con el título por defecto.");
            await Task.Delay(50);
        }
    }

    /// <summary>
    /// El cliente falso es compartido y el servicio de títulos trabaja en segundo plano: un título encolado por
    /// otro test puede llegar durante este. Cada test usa un mensaje único y solo mira sus propias peticiones.
    /// </summary>
    private List<List<ChatMessage>> TitleRequestsFor(string firstUserMessage) =>
        _fake.ResponseRequests.Where(r => r[^1].Text == firstUserMessage).ToList();

    private static string UniqueMessage() => $"Pregunta {Guid.NewGuid():N}";

    /// <summary>Margen para que el servicio en segundo plano procese lo que hubiera en la cola.</summary>
    private static Task SettleAsync() => Task.Delay(500);
}

/// <summary>Tarea 8.1 — Normalización del texto del modelo y truncado a 60 caracteres.</summary>
public class TitleTextTests
{
    [Theory]
    [InlineData("Receta de paella", "Receta de paella")]
    [InlineData("\"Receta de paella\"", "Receta de paella")]
    [InlineData("«Receta de paella».", "Receta de paella")]
    [InlineData("# Receta de paella\nOtra línea", "Receta de paella")]
    [InlineData("**Receta de paella**", "Receta de paella")]
    [InlineData("Título: Receta de paella", "Receta de paella")]
    [InlineData("\n\n  Receta   de   paella  \n", "Receta de paella")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Normaliza_la_respuesta_del_modelo(string? raw, string expected) =>
        Assert.Equal(expected, TitleGenerator.Normalize(raw));

    [Fact]
    public void Un_texto_de_60_caracteres_no_se_corta()
    {
        var text = new string('a', 60);

        Assert.Equal(text, TitleGenerator.Truncate(text));
    }

    [Fact]
    public void Un_texto_largo_se_corta_en_una_palabra_con_puntos_suspensivos()
    {
        var title = TitleGenerator.Truncate("Necesito ayuda para planificar un viaje de dos semanas por el norte de España");

        Assert.Equal("Necesito ayuda para planificar un viaje de dos semanas por…", title);
        Assert.True(title.Length <= TitleGenerator.MaxLength);
    }

    [Fact]
    public void Una_palabra_muy_larga_se_corta_a_60_caracteres()
    {
        var title = TitleGenerator.Truncate(new string('x', 100));

        Assert.Equal(TitleGenerator.MaxLength, title.Length);
        Assert.EndsWith("…", title);
    }
}
