using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RidePlanner.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddTripApprovalIdempotencyKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ApprovalIdempotencyKey",
                table: "Trips",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Trips_OwnerUserId_ApprovalIdempotencyKey",
                table: "Trips",
                columns: new[] { "OwnerUserId", "ApprovalIdempotencyKey" },
                unique: true,
                filter: "\"ApprovalIdempotencyKey\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Trips_OwnerUserId_ApprovalIdempotencyKey",
                table: "Trips");

            migrationBuilder.DropColumn(
                name: "ApprovalIdempotencyKey",
                table: "Trips");
        }
    }
}
