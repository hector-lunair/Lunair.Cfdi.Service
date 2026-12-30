using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lunair.Cfdi.Service.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261230173527_AddIdempotency : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "IdempotencyKey",
            table: "Invoices",
            type: "character varying(100)",
            maxLength: 100,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<byte[]>(
            name: "RequestHash",
            table: "Invoices",
            type: "bytea",
            nullable: false,
            defaultValue: new byte[0]);

        migrationBuilder.AddColumn<byte[]>(
            name: "SealedXmlHash",
            table: "Invoices",
            type: "bytea",
            nullable: false,
            defaultValue: new byte[0]);

        migrationBuilder.CreateIndex(
            name: "IX_Invoices_IssuerRfc_IdempotencyKey",
            table: "Invoices",
            columns: new[] { "IssuerRfc", "IdempotencyKey" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Invoices_SealedXmlHash",
            table: "Invoices",
            column: "SealedXmlHash",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Invoices_IssuerRfc_IdempotencyKey",
            table: "Invoices");

        migrationBuilder.DropIndex(
            name: "IX_Invoices_SealedXmlHash",
            table: "Invoices");

        migrationBuilder.DropColumn(
            name: "IdempotencyKey",
            table: "Invoices");

        migrationBuilder.DropColumn(
            name: "RequestHash",
            table: "Invoices");

        migrationBuilder.DropColumn(
            name: "SealedXmlHash",
            table: "Invoices");
    }
}
