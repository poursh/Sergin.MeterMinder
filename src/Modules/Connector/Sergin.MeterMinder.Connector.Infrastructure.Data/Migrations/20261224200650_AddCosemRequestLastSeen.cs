using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sergin.MeterMinder.Connector.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class AddCosemRequestLastSeen : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTime>(
            name: "last_seen_at_utc",
            schema: "cn",
            table: "cosem_request",
            type: "timestamp with time zone",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "last_seen_at_utc",
            schema: "cn",
            table: "cosem_request");
    }
}
