using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SukoonDesk.Api.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class FechsComplaintWorkflow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SuspendedUntil",
                table: "TenantMemberships",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SuspensionReason",
                table: "TenantMemberships",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<Guid>(
                name: "BlockId",
                table: "PublicMembers",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ApprovedAt",
                table: "Complaints",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ApprovedByMembershipId",
                table: "Complaints",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "BlockId",
                table: "Complaints",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DeclineReason",
                table: "Complaints",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "PolicyAcceptedAt",
                table: "Complaints",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Blocks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    SupervisorMembershipId = table.Column<Guid>(type: "uuid", nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Blocks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Blocks_TenantMemberships_SupervisorMembershipId",
                        column: x => x.SupervisorMembershipId,
                        principalTable: "TenantMemberships",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_Blocks_TenantProjects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "TenantProjects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Blocks_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PublicMembers_BlockId",
                table: "PublicMembers",
                column: "BlockId");

            migrationBuilder.CreateIndex(
                name: "IX_Complaints_BlockId",
                table: "Complaints",
                column: "BlockId");

            migrationBuilder.CreateIndex(
                name: "IX_Blocks_ProjectId",
                table: "Blocks",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_Blocks_SupervisorMembershipId",
                table: "Blocks",
                column: "SupervisorMembershipId");

            migrationBuilder.CreateIndex(
                name: "IX_Blocks_TenantId_ProjectId_Code",
                table: "Blocks",
                columns: new[] { "TenantId", "ProjectId", "Code" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Complaints_Blocks_BlockId",
                table: "Complaints",
                column: "BlockId",
                principalTable: "Blocks",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_PublicMembers_Blocks_BlockId",
                table: "PublicMembers",
                column: "BlockId",
                principalTable: "Blocks",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Complaints_Blocks_BlockId",
                table: "Complaints");

            migrationBuilder.DropForeignKey(
                name: "FK_PublicMembers_Blocks_BlockId",
                table: "PublicMembers");

            migrationBuilder.DropTable(
                name: "Blocks");

            migrationBuilder.DropIndex(
                name: "IX_PublicMembers_BlockId",
                table: "PublicMembers");

            migrationBuilder.DropIndex(
                name: "IX_Complaints_BlockId",
                table: "Complaints");

            migrationBuilder.DropColumn(
                name: "SuspendedUntil",
                table: "TenantMemberships");

            migrationBuilder.DropColumn(
                name: "SuspensionReason",
                table: "TenantMemberships");

            migrationBuilder.DropColumn(
                name: "BlockId",
                table: "PublicMembers");

            migrationBuilder.DropColumn(
                name: "ApprovedAt",
                table: "Complaints");

            migrationBuilder.DropColumn(
                name: "ApprovedByMembershipId",
                table: "Complaints");

            migrationBuilder.DropColumn(
                name: "BlockId",
                table: "Complaints");

            migrationBuilder.DropColumn(
                name: "DeclineReason",
                table: "Complaints");

            migrationBuilder.DropColumn(
                name: "PolicyAcceptedAt",
                table: "Complaints");
        }
    }
}
