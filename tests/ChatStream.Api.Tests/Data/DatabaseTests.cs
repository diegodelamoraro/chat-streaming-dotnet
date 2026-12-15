using ChatStream.Api.Data;
using ChatStream.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ChatStream.Api.Tests.Data;

[Collection(ApiCollection.Name)]
public class DatabaseTests(ChatStreamApiFactory factory)
{
    [Fact]
    public async Task No_se_permiten_dos_mensajes_generating_en_la_misma_conversacion()
    {
        factory.CreateClient();
        var now = DateTimeOffset.UtcNow;

        var conversation = await factory.WithDbAsync(db => TestData.CreateConversationAsync(db, now));

        await factory.WithDbAsync(async db =>
        {
            db.Messages.Add(TestData.AssistantMessage(conversation.Id, MessageStatus.Generating, now));
            await db.SaveChangesAsync();
        });

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => factory.WithDbAsync(async db =>
        {
            db.Messages.Add(TestData.AssistantMessage(conversation.Id, MessageStatus.Generating, now));
            await db.SaveChangesAsync();
        }));

        var pg = Assert.IsType<PostgresException>(ex.InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, pg.SqlState);
        Assert.Equal(AppDbContext.OneGeneratingPerConversationIndex, pg.ConstraintName);
    }

    [Fact]
    public async Task Varios_mensajes_finalizados_en_la_misma_conversacion_estan_permitidos()
    {
        factory.CreateClient();
        var now = DateTimeOffset.UtcNow;
        var conversation = await factory.WithDbAsync(db => TestData.CreateConversationAsync(db, now));

        await factory.WithDbAsync(async db =>
        {
            db.Messages.Add(TestData.AssistantMessage(conversation.Id, MessageStatus.Completed, now));
            db.Messages.Add(TestData.AssistantMessage(conversation.Id, MessageStatus.Completed, now.AddSeconds(1)));
            db.Messages.Add(TestData.AssistantMessage(conversation.Id, MessageStatus.Generating, now.AddSeconds(2)));
            await db.SaveChangesAsync();
        });

        var count = await factory.WithDbAsync(db => db.Messages.CountAsync(m => m.ConversationId == conversation.Id));
        Assert.Equal(3, count);
    }

    [Fact]
    public async Task La_limpieza_marca_como_error_solo_los_generating_de_mas_de_10_minutos()
    {
        factory.CreateClient();
        var now = DateTimeOffset.UtcNow;

        var antigua = await factory.WithDbAsync(db => TestData.CreateConversationAsync(db, now));
        var reciente = await factory.WithDbAsync(db => TestData.CreateConversationAsync(db, now));

        var (huerfano, enCurso) = await factory.WithDbAsync(async db =>
        {
            var h = TestData.AssistantMessage(antigua.Id, MessageStatus.Generating, now.AddMinutes(-11));
            var e = TestData.AssistantMessage(reciente.Id, MessageStatus.Generating, now.AddMinutes(-2));
            db.Messages.AddRange(h, e);
            await db.SaveChangesAsync();
            return (h.Id, e.Id);
        });

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var cleaner = scope.ServiceProvider.GetRequiredService<OrphanedGenerationCleaner>();
            await cleaner.CleanAsync();
        }

        var estados = await factory.WithDbAsync(db => db.Messages
            .Where(m => m.Id == huerfano || m.Id == enCurso)
            .ToDictionaryAsync(m => m.Id, m => m.Status));

        Assert.Equal(MessageStatus.Error, estados[huerfano]);
        Assert.Equal(MessageStatus.Generating, estados[enCurso]);
    }
}
