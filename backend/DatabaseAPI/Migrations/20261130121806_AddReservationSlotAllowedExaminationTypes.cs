using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DatabaseAPI.Migrations
{
    /// <inheritdoc />
    public partial class AddReservationSlotAllowedExaminationTypes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ReservationSlotExaminationTypes",
                columns: table => new
                {
                    ReservationSlotId = table.Column<int>(type: "int", nullable: false),
                    ExaminationTypeId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReservationSlotExaminationTypes", x => new { x.ReservationSlotId, x.ExaminationTypeId });
                    table.ForeignKey(
                        name: "FK_ReservationSlotExaminationTypes_ExaminationTypes_Examination~",
                        column: x => x.ExaminationTypeId,
                        principalTable: "ExaminationTypes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReservationSlotExaminationTypes_ReservationSlots_Reservation~",
                        column: x => x.ReservationSlotId,
                        principalTable: "ReservationSlots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_ReservationSlotExaminationTypes_ExaminationTypeId",
                table: "ReservationSlotExaminationTypes",
                column: "ExaminationTypeId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ReservationSlotExaminationTypes");
        }
    }
}
