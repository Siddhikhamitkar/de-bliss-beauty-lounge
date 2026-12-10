using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DeBliss.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCampaigns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CampaignOfferId",
                table: "Appointments",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "OfferPriceSnapshot",
                table: "Appointments",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OfferTermsSnapshot",
                table: "Appointments",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OfferTitleSnapshot",
                table: "Appointments",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Campaigns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Type = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    BannerImageUrl = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    StartsAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    EndsAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    PublishState = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Theme = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ShowFlashSection = table.Column<bool>(type: "bit", nullable: false),
                    ShowMonthlySection = table.Column<bool>(type: "bit", nullable: false),
                    DisplayOrder = table.Column<int>(type: "int", nullable: false),
                    PublishedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Campaigns", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CampaignOffers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CampaignId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Section = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ServiceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    ImageUrl = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    OriginalPrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    PromoPrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ValidFrom = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ValidUntil = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    BookingClosesAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    TotalSlots = table.Column<int>(type: "int", nullable: true),
                    MaxBookingsPerDay = table.Column<int>(type: "int", nullable: true),
                    EligibleDays = table.Column<int>(type: "int", nullable: false),
                    WindowStart = table.Column<TimeOnly>(type: "time", nullable: true),
                    WindowEnd = table.Column<TimeOnly>(type: "time", nullable: true),
                    MinimumNoticeMinutes = table.Column<int>(type: "int", nullable: false),
                    AvailabilityMode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Terms = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    DisplayOrder = table.Column<int>(type: "int", nullable: false),
                    IsPaused = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CampaignOffers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CampaignOffers_Campaigns_CampaignId",
                        column: x => x.CampaignId,
                        principalTable: "Campaigns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CampaignOffers_Services_ServiceId",
                        column: x => x.ServiceId,
                        principalTable: "Services",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CampaignOfferDates",
                columns: table => new
                {
                    CampaignOfferId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CampaignOfferDates", x => new { x.CampaignOfferId, x.Date });
                    table.ForeignKey(
                        name: "FK_CampaignOfferDates_CampaignOffers_CampaignOfferId",
                        column: x => x.CampaignOfferId,
                        principalTable: "CampaignOffers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CampaignOfferReservedSlots",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CampaignOfferId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StartsAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    StaffId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CampaignOfferReservedSlots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CampaignOfferReservedSlots_CampaignOffers_CampaignOfferId",
                        column: x => x.CampaignOfferId,
                        principalTable: "CampaignOffers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CampaignOfferReservedSlots_Staff_StaffId",
                        column: x => x.StaffId,
                        principalTable: "Staff",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CampaignOfferStaff",
                columns: table => new
                {
                    CampaignOfferId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StaffId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CampaignOfferStaff", x => new { x.CampaignOfferId, x.StaffId });
                    table.ForeignKey(
                        name: "FK_CampaignOfferStaff_CampaignOffers_CampaignOfferId",
                        column: x => x.CampaignOfferId,
                        principalTable: "CampaignOffers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CampaignOfferStaff_Staff_StaffId",
                        column: x => x.StaffId,
                        principalTable: "Staff",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Appointments_CampaignOfferId_Status",
                table: "Appointments",
                columns: new[] { "CampaignOfferId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_CampaignOfferReservedSlots_CampaignOfferId_StartsAt",
                table: "CampaignOfferReservedSlots",
                columns: new[] { "CampaignOfferId", "StartsAt" });

            migrationBuilder.CreateIndex(
                name: "IX_CampaignOfferReservedSlots_StaffId",
                table: "CampaignOfferReservedSlots",
                column: "StaffId");

            migrationBuilder.CreateIndex(
                name: "IX_CampaignOffers_CampaignId_Section_DisplayOrder",
                table: "CampaignOffers",
                columns: new[] { "CampaignId", "Section", "DisplayOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_CampaignOffers_ServiceId",
                table: "CampaignOffers",
                column: "ServiceId");

            migrationBuilder.CreateIndex(
                name: "IX_CampaignOfferStaff_StaffId",
                table: "CampaignOfferStaff",
                column: "StaffId");

            migrationBuilder.CreateIndex(
                name: "IX_Campaigns_PublishState_StartsAt_EndsAt",
                table: "Campaigns",
                columns: new[] { "PublishState", "StartsAt", "EndsAt" });

            migrationBuilder.AddForeignKey(
                name: "FK_Appointments_CampaignOffers_CampaignOfferId",
                table: "Appointments",
                column: "CampaignOfferId",
                principalTable: "CampaignOffers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Appointments_CampaignOffers_CampaignOfferId",
                table: "Appointments");

            migrationBuilder.DropTable(
                name: "CampaignOfferDates");

            migrationBuilder.DropTable(
                name: "CampaignOfferReservedSlots");

            migrationBuilder.DropTable(
                name: "CampaignOfferStaff");

            migrationBuilder.DropTable(
                name: "CampaignOffers");

            migrationBuilder.DropTable(
                name: "Campaigns");

            migrationBuilder.DropIndex(
                name: "IX_Appointments_CampaignOfferId_Status",
                table: "Appointments");

            migrationBuilder.DropColumn(
                name: "CampaignOfferId",
                table: "Appointments");

            migrationBuilder.DropColumn(
                name: "OfferPriceSnapshot",
                table: "Appointments");

            migrationBuilder.DropColumn(
                name: "OfferTermsSnapshot",
                table: "Appointments");

            migrationBuilder.DropColumn(
                name: "OfferTitleSnapshot",
                table: "Appointments");
        }
    }
}
