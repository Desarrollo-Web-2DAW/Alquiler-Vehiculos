using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Alquiler_Vehiculos.Migrations
{
    /// <inheritdoc />
    public partial class AddEventos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "eventos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ReservaId = table.Column<Guid>(type: "uuid", nullable: true),
                    VehiculoId = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: false),
                    Tipo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Fecha = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Importe = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: true),
                    Marca = table.Column<string>(type: "text", nullable: false),
                    Modelo = table.Column<string>(type: "text", nullable: false),
                    TipoCategoria = table.Column<string>(type: "text", nullable: false),
                    PolizaId = table.Column<Guid>(type: "uuid", nullable: true),
                    NombrePoliza = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    EstadoExportacion = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    FechaExportacion = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    IntentosExportacion = table.Column<int>(type: "integer", nullable: false),
                    UltimoError = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_eventos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_eventos_reservas_ReservaId",
                        column: x => x.ReservaId,
                        principalTable: "reservas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_eventos_EstadoExportacion_Fecha",
                table: "eventos",
                columns: new[] { "EstadoExportacion", "Fecha" });

            migrationBuilder.CreateIndex(
                name: "IX_eventos_ReservaId",
                table: "eventos",
                column: "ReservaId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "eventos");
        }
    }
}
