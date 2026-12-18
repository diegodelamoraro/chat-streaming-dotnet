using System.Net;
using System.Net.Http.Json;
using ChatStream.Api.Data;
using ChatStream.Api.Features.Usage;
using ChatStream.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ChatStream.Api.Tests.Usage;

/// <summary>Tarea 7.4 — Requirement: Resumen de consumo del usuario (GET /api/usage).</summary>
[Collection(ApiCollection.Name)]
public class UsageSummaryTests(ChatStreamApiFactory factory)
{
    /// <summary>Reloj fijo a mitad de junio: el mes en curso empieza el 1 de junio a las 00:00 UTC.</summary>
    private static readonly DateTimeOffset Now = new(2026, 6, 15, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset MonthStart = new(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Devuelve_totales_historicos_y_del_mes_solo_con_las_conversaciones_del_usuario()
    {
        await using var app = factory.WithWebHostBuilder(b =>
            b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(new MutableTimeProvider(Now))));
        var client = await NewUserClientAsync(app);
        var first = await client.CreateConversationAsync();
        var second = await client.CreateConversationAsync();

        await factory.AddMessagesAsync(
            // Mes en curso: justo en el límite y a mitad de mes, en dos conversaciones.
            Response(first.Id, MonthStart, 1_000, 200, 0.004000m),
            Response(second.Id, Now.AddDays(-5), 500, 100, 0.002000m),
            // Cancelada este mes: cuenta como respuesta, pero no suma tokens ni coste.
            Response(first.Id, Now.AddDays(-1), null, null, null, MessageStatus.Cancelled),
            // Meses anteriores: solo en el total histórico.
            Response(first.Id, MonthStart.AddTicks(-TimeSpan.TicksPerMicrosecond), 3_000, 600, 0.012000m),
            Response(second.Id, new DateTimeOffset(2025, 12, 24, 10, 0, 0, TimeSpan.Zero), 100, 50, 0.000700m),
            // Los mensajes del usuario y las respuestas aún generándose no son respuestas terminadas.
            ConversationsApi.UserMessage(first.Id, "Pregunta", Now.AddDays(-2)),
            Response(second.Id, Now, null, null, null, MessageStatus.Generating));

        // Otro usuario con consumo este mes: no debe sumar.
        var other = await NewUserClientAsync(app);
        var foreign = await other.CreateConversationAsync();
        await factory.AddMessagesAsync(Response(foreign.Id, Now.AddDays(-3), 9_999, 9_999, 9.999999m));

        var summary = (await client.GetFromJsonAsync<UsageSummary>("/api/usage", ConversationsApi.Json))!;

        Assert.Equal(MonthStart, summary.MonthStart);
        Assert.Equal(new UsagePeriod(3, 1_500, 300, 0.006000m), summary.CurrentMonth);
        Assert.Equal(new UsagePeriod(5, 4_600, 950, 0.018700m), summary.Total);
    }

    [Fact]
    public async Task Un_usuario_sin_respuestas_recibe_ceros()
    {
        var client = await factory.NewUserClientAsync();
        await client.CreateConversationAsync();

        var summary = (await client.GetFromJsonAsync<UsageSummary>("/api/usage", ConversationsApi.Json))!;

        Assert.Equal(UsagePeriod.Empty, summary.Total);
        Assert.Equal(UsagePeriod.Empty, summary.CurrentMonth);
    }

    [Fact]
    public async Task Incluye_las_respuestas_generadas_por_la_API()
    {
        factory.ChatClient.Reset();
        var client = await factory.NewUserClientAsync();
        var conversation = await client.CreateConversationAsync();

        await client.SendAndReadAllAsync(conversation.Id, "Hola");
        await client.SendAndReadAllAsync(conversation.Id, "Otra vez");

        var summary = (await client.GetFromJsonAsync<UsageSummary>("/api/usage", ConversationsApi.Json))!;
        Assert.Equal(new UsagePeriod(2, 2_400, 600, 0.010800m), summary.Total);
        Assert.Equal(summary.Total, summary.CurrentMonth);
    }

    [Fact]
    public async Task Sin_token_responde_401()
    {
        var response = await factory.CreateClient().GetAsync("/api/usage");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static async Task<HttpClient> NewUserClientAsync(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> app)
    {
        var client = app.CreateClient();
        return client.WithToken((await AuthApi.RegisterAndLoginAsync(client)).AccessToken);
    }

    private static Message Response(
        Guid conversationId, DateTimeOffset createdAt, int? input, int? output, decimal? cost,
        MessageStatus status = MessageStatus.Completed) => new()
    {
        ConversationId = conversationId,
        Role = MessageRole.Assistant,
        Content = "respuesta",
        Status = status,
        ModelId = ChatStreamApiFactory.DefaultModelId,
        InputTokens = input,
        OutputTokens = output,
        CostUsd = cost,
        CreatedAt = createdAt,
    };
}
