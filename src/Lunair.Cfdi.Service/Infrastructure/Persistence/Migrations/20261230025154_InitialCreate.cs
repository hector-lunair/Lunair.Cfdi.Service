using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Lunair.Cfdi.Service.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261230025154_InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "DataProtectionKeys",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                FriendlyName = table.Column<string>(type: "text", nullable: true),
                Xml = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DataProtectionKeys", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "DigitalSeals",
            columns: table => new
            {
                Number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                Rfc = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: false),
                ValidFrom = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ValidTo = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Certificate = table.Column<byte[]>(type: "bytea", nullable: false),
                ProtectedKey = table.Column<byte[]>(type: "bytea", nullable: false),
                ProtectedPassword = table.Column<byte[]>(type: "bytea", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DigitalSeals", x => x.Number);
            });

        migrationBuilder.CreateTable(
            name: "Invoices",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Type = table.Column<string>(type: "text", nullable: false),
                IssuerRfc = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: false),
                ReceiverRfc = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: false),
                Series = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: true),
                Folio = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                Total = table.Column<decimal>(type: "numeric", nullable: false),
                Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                SealedXml = table.Column<byte[]>(type: "bytea", nullable: false),
                Status = table.Column<string>(type: "text", nullable: false),
                Pac = table.Column<string>(type: "text", nullable: true),
                RejectionReason = table.Column<string>(type: "text", nullable: true),
                Uuid = table.Column<Guid>(type: "uuid", nullable: true),
                StampedXml = table.Column<byte[]>(type: "bytea", nullable: true),
                StampedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Invoices", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_DigitalSeals_Rfc",
            table: "DigitalSeals",
            column: "Rfc");

        migrationBuilder.CreateIndex(
            name: "IX_Invoices_IssuerRfc_CreatedAt",
            table: "Invoices",
            columns: new[] { "IssuerRfc", "CreatedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_Invoices_Uuid",
            table: "Invoices",
            column: "Uuid",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "DataProtectionKeys");

        migrationBuilder.DropTable(
            name: "DigitalSeals");

        migrationBuilder.DropTable(
            name: "Invoices");
    }
}
