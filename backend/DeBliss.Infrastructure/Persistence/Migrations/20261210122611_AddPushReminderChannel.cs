using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DeBliss.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPushReminderChannel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AppointmentReminders_AppointmentId_ReminderType_ScheduledAt",
                table: "AppointmentReminders");

            migrationBuilder.CreateIndex(
                name: "IX_AppointmentReminders_AppointmentId_ReminderType_Channel_ScheduledAt",
                table: "AppointmentReminders",
                columns: new[] { "AppointmentId", "ReminderType", "Channel", "ScheduledAt" },
                unique: true,
                filter: "[Status] = 'Pending'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AppointmentReminders_AppointmentId_ReminderType_Channel_ScheduledAt",
                table: "AppointmentReminders");

            migrationBuilder.CreateIndex(
                name: "IX_AppointmentReminders_AppointmentId_ReminderType_ScheduledAt",
                table: "AppointmentReminders",
                columns: new[] { "AppointmentId", "ReminderType", "ScheduledAt" },
                unique: true,
                filter: "[Status] = 'Pending'");
        }
    }
}
