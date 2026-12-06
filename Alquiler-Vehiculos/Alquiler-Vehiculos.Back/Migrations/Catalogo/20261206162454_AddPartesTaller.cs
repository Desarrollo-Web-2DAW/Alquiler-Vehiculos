using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Alquiler_Vehiculos.Migrations.Catalogo
{
    /// <inheritdoc />
    public partial class AddPartesTaller : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "partes_taller",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Fecha = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    QuienLoTramita = table.Column<Guid>(type: "uuid", nullable: false),
                    Descripcion = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    VehiculoId = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: false),
                    Estado = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_partes_taller", x => x.Id);
                    table.ForeignKey(
                        name: "FK_partes_taller_Vehiculos_VehiculoId",
                        column: x => x.VehiculoId,
                        principalTable: "Vehiculos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_partes_taller_Estado",
                table: "partes_taller",
                column: "Estado");

            migrationBuilder.CreateIndex(
                name: "IX_partes_taller_VehiculoId",
                table: "partes_taller",
                column: "VehiculoId");

            migrationBuilder.CreateIndex(
                name: "UX_partes_taller_vehiculo_abierto",
                table: "partes_taller",
                column: "VehiculoId",
                unique: true,
                filter: "\"Estado\" = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "partes_taller");
        }
    }
}
