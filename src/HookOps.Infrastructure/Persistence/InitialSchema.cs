using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace HookOps.Infrastructure.Persistence;

[DbContext(typeof(HookOpsDbContext))]
[Migration("20260101000000_InitialSchema")]
public sealed class InitialSchema : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable("events", table => new
        {
            Id = table.Column<Guid>("uuid"), EventType = table.Column<string>("character varying(200)", maxLength: 200),
            Payload = table.Column<string>("jsonb"), CreatedAt = table.Column<DateTimeOffset>("timestamp with time zone"),
            Status = table.Column<string>("character varying(32)", maxLength: 32), CompletedAt = table.Column<DateTimeOffset>("timestamp with time zone", nullable: true)
        }, constraints: table => table.PrimaryKey("PK_events", x => x.Id));
        migrationBuilder.CreateTable("delivery_attempts", table => new
        {
            Id = table.Column<Guid>("uuid"), EventId = table.Column<Guid>("uuid"), AttemptNumber = table.Column<int>("integer"),
            StartedAt = table.Column<DateTimeOffset>("timestamp with time zone"), CompletedAt = table.Column<DateTimeOffset>("timestamp with time zone", nullable: true),
            StatusCode = table.Column<int>("integer", nullable: true), Error = table.Column<string>("character varying(4000)", maxLength: 4000, nullable: true),
            Succeeded = table.Column<bool>("boolean")
        }, constraints: table => { table.PrimaryKey("PK_delivery_attempts", x => x.Id); table.ForeignKey("FK_delivery_attempts_events_EventId", x => x.EventId, "events", "Id", onDelete: ReferentialAction.Cascade); });
        migrationBuilder.CreateIndex("IX_delivery_attempts_EventId_AttemptNumber", "delivery_attempts", new[] { "EventId", "AttemptNumber" }, unique: true);
    }
    protected override void Down(MigrationBuilder migrationBuilder) { migrationBuilder.DropTable("delivery_attempts"); migrationBuilder.DropTable("events"); }
}
