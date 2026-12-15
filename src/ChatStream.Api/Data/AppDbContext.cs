using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace ChatStream.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityDbContext<AppUser>(options)
{
    public const string OneGeneratingPerConversationIndex = "IX_Messages_OneGeneratingPerConversation";

    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<Message> Messages => Set<Message>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<Conversation>(c =>
        {
            c.Property(x => x.Title).HasMaxLength(100).IsRequired();
            c.Property(x => x.ModelId).HasMaxLength(100).IsRequired();

            c.HasOne(x => x.User)
                .WithMany(u => u.Conversations)
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            // Listado del usuario ordenado por última actividad (la más reciente primero).
            c.HasIndex(x => new { x.UserId, x.LastActivityAt })
                .IsDescending(false, true);
        });

        builder.Entity<Message>(m =>
        {
            m.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
            m.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            m.Property(x => x.ModelId).HasMaxLength(100);
            m.Property(x => x.CostUsd).HasPrecision(18, 6);

            m.HasOne(x => x.Conversation)
                .WithMany(c => c.Messages)
                .HasForeignKey(x => x.ConversationId)
                .OnDelete(DeleteBehavior.Cascade);

            // Historial en orden cronológico.
            m.HasIndex(x => new { x.ConversationId, x.CreatedAt });

            // Como máximo una respuesta generándose por conversación (design.md, decisión 4).
            m.HasIndex(x => x.ConversationId, OneGeneratingPerConversationIndex)
                .IsUnique()
                .HasFilter($"\"{nameof(Message.Status)}\" = '{nameof(MessageStatus.Generating)}'");
        });
    }
}
