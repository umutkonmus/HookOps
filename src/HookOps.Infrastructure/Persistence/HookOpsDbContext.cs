using HookOps.Domain.Events;
using Microsoft.EntityFrameworkCore;

namespace HookOps.Infrastructure.Persistence;

public sealed class HookOpsDbContext(DbContextOptions<HookOpsDbContext> options) : DbContext(options)
{
    public DbSet<EventRecord> Events => Set<EventRecord>();
    public DbSet<DeliveryAttempt> DeliveryAttempts => Set<DeliveryAttempt>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<ApiKey> ApiKeys => Set<ApiKey>();
    public DbSet<WebhookRoute> WebhookRoutes => Set<WebhookRoute>();
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var events = modelBuilder.Entity<EventRecord>();
        events.ToTable("events"); events.HasKey(x => x.Id);
        events.Property(x => x.Id).ValueGeneratedNever();
        events.Property(x => x.EventType).HasMaxLength(200).IsRequired();
        events.Property(x => x.Payload).HasColumnType("jsonb").IsRequired();
        events.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
        events.HasMany(x => x.DeliveryAttempts).WithOne().HasForeignKey(x => x.EventId);
        var attempts = modelBuilder.Entity<DeliveryAttempt>();
        attempts.ToTable("delivery_attempts"); attempts.HasKey(x => x.Id);
        attempts.Property(x => x.Id).ValueGeneratedNever();
        attempts.Property(x => x.Error).HasMaxLength(4000);
        attempts.HasIndex(x => new { x.EventId, x.AttemptNumber }).IsUnique();
        var outbox = modelBuilder.Entity<OutboxMessage>();
        outbox.ToTable("outbox_messages"); outbox.HasKey(x => x.Id);
        outbox.Property(x => x.Id).ValueGeneratedNever();
        outbox.Property(x => x.Payload).HasColumnType("jsonb").IsRequired();
        outbox.Property(x => x.LastError).HasMaxLength(2000);
        outbox.HasIndex(x => new { x.PublishedAt, x.NextAttemptAt, x.OccurredAt });
        var apiKeys = modelBuilder.Entity<ApiKey>();
        apiKeys.ToTable("api_keys"); apiKeys.HasKey(x => x.Id);
        apiKeys.Property(x => x.Id).ValueGeneratedNever();
        apiKeys.Property(x => x.Name).HasMaxLength(200).IsRequired();
        apiKeys.Property(x => x.KeyHash).HasMaxLength(64).IsRequired();
        apiKeys.HasIndex(x => x.KeyHash).IsUnique();
        var routes = modelBuilder.Entity<WebhookRoute>();
        routes.ToTable("webhook_routes"); routes.HasKey(x => x.Id);
        routes.Property(x => x.Id).ValueGeneratedNever();
        routes.Property(x => x.EventType).HasMaxLength(200).IsRequired();
        routes.Property(x => x.Url).HasMaxLength(2048).IsRequired();
        routes.HasIndex(x => x.EventType).IsUnique();
    }
}
