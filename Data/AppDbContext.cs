// using Microsoft.EntityFrameworkCore;
// using SecureChat.Api.Models;

// namespace SecureChat.Api.Data;

// public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
// {
//     public DbSet<User> Users => Set<User>();

//     protected override void OnModelCreating(ModelBuilder modelBuilder)
//     {
//         modelBuilder.Entity<User>(entity =>
//         {
//             entity.HasKey(user => user.Id);
//             entity.HasIndex(user => user.Username).IsUnique();
//             entity.HasIndex(user => user.Email).IsUnique();
//             entity.Property(user => user.Username).IsRequired().HasMaxLength(50);
//             entity.Property(user => user.Email).IsRequired().HasMaxLength(254);
//             entity.Property(user => user.PasswordHash).IsRequired();
//             entity.Property(user => user.Role).IsRequired().HasMaxLength(50);
//         });
//     }
// }


using Microsoft.EntityFrameworkCore;
using SecureChat.Api.Models;

namespace SecureChat.Api.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<ConversationParticipant> ConversationParticipants => Set<ConversationParticipant>();
    public DbSet<Message> Messages => Set<Message>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<User>(entity =>
        {
            entity.HasIndex(u => u.Username).IsUnique();
            entity.HasIndex(u => u.Email).IsUnique();
        });

        modelBuilder.Entity<ConversationParticipant>(entity =>
        {
            entity.HasKey(cp => new { cp.ConversationId, cp.UserId });

            entity.HasOne(cp => cp.Conversation)
                .WithMany(c => c.Participants)
                .HasForeignKey(cp => cp.ConversationId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(cp => cp.User)
                .WithMany()
                .HasForeignKey(cp => cp.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Message>(entity =>
        {
            entity.HasIndex(m => new { m.ConversationId, m.SentAtUtc });

            entity.HasOne(m => m.Conversation)
                .WithMany(c => c.Messages)
                .HasForeignKey(m => m.ConversationId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(m => m.Sender)
                .WithMany()
                .HasForeignKey(m => m.SenderId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}