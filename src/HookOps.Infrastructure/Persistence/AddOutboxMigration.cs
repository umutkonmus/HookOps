using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace HookOps.Infrastructure.Persistence;

[DbContext(typeof(HookOpsDbContext))]
[Migration("20260722000000_AddOutbox")]
public sealed class AddOutboxMigration : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable("outbox_messages", table => new
        {
            Id = table.Column<Guid>("uuid"), Payload = table.Column<string>("jsonb"),
            OccurredAt = table.Column<DateTimeOffset>("timestamp with time zone"), PublishedAt = table.Column<DateTimeOffset>("timestamp with time zone", nullable: true),
            PublishAttempts = table.Column<int>("integer"), LastError = table.Column<string>("character varying(2000)", maxLength: 2000, nullable: true),
            NextAttemptAt = table.Column<DateTimeOffset>("timestamp with time zone", nullable: true)
        }, constraints: table => table.PrimaryKey("PK_outbox_messages", x => x.Id));
        migrationBuilder.CreateIndex("IX_outbox_messages_PublishedAt_NextAttemptAt_OccurredAt", "outbox_messages", new[] { "PublishedAt", "NextAttemptAt", "OccurredAt" });
        migrationBuilder.CreateTable("api_keys", table => new
        {
            Id = table.Column<Guid>("uuid"), Name = table.Column<string>("character varying(200)", maxLength: 200),
            KeyHash = table.Column<string>("character varying(64)", maxLength: 64), CreatedAt = table.Column<DateTimeOffset>("timestamp with time zone"),
            IsActive = table.Column<bool>("boolean")
        }, constraints: table => table.PrimaryKey("PK_api_keys", x => x.Id));
        migrationBuilder.CreateIndex("IX_api_keys_KeyHash", "api_keys", "KeyHash", unique: true);
        migrationBuilder.CreateTable("webhook_routes", table => new
        {
            Id = table.Column<Guid>("uuid"), EventType = table.Column<string>("character varying(200)", maxLength: 200),
            Url = table.Column<string>("character varying(2048)", maxLength: 2048), CreatedAt = table.Column<DateTimeOffset>("timestamp with time zone"),
            IsActive = table.Column<bool>("boolean")
        }, constraints: table => table.PrimaryKey("PK_webhook_routes", x => x.Id));
        migrationBuilder.CreateIndex("IX_webhook_routes_EventType", "webhook_routes", "EventType", unique: true);
    }
    protected override void Down(MigrationBuilder migrationBuilder) { migrationBuilder.DropTable("api_keys"); migrationBuilder.DropTable("webhook_routes"); migrationBuilder.DropTable("outbox_messages"); }
}
