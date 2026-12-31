using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class AddCosemRequestAccessSelection : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<byte>(
            name: "access_selector",
            schema: "dc",
            table: "cosem_request",
            type: "smallint",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "access_xml",
            schema: "dc",
            table: "cosem_request",
            type: "text",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "access_selector",
            schema: "dc",
            table: "cosem_request");

        migrationBuilder.DropColumn(
            name: "access_xml",
            schema: "dc",
            table: "cosem_request");
    }
}
