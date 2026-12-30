using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lunair.Cfdi.Service.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261230222804_AddCancellation : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "Cancellation_ConfirmedAt",
            table: "Invoices",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "Cancellation_Reason",
            table: "Invoices",
            type: "character varying(2)",
            maxLength: 2,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "Cancellation_RejectionReason",
            table: "Invoices",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "Cancellation_ReplacementUuid",
            table: "Invoices",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "Cancellation_RequestedAt",
            table: "Invoices",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "Cancellation_Status",
            table: "Invoices",
            type: "text",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "Cancellation_ConfirmedAt",
            table: "Invoices");

        migrationBuilder.DropColumn(
            name: "Cancellation_Reason",
            table: "Invoices");

        migrationBuilder.DropColumn(
            name: "Cancellation_RejectionReason",
            table: "Invoices");

        migrationBuilder.DropColumn(
            name: "Cancellation_ReplacementUuid",
            table: "Invoices");

        migrationBuilder.DropColumn(
            name: "Cancellation_RequestedAt",
            table: "Invoices");

        migrationBuilder.DropColumn(
            name: "Cancellation_Status",
            table: "Invoices");
    }
}
