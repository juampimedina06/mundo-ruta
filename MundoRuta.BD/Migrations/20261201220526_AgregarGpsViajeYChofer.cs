using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MundoRuta.BD.Migrations
{
    /// <inheritdoc />
    public partial class AgregarGpsViajeYChofer : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "LatitudActualChofer",
                table: "Viajes",
                type: "float",
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<double>(
                name: "LatitudDestino",
                table: "Viajes",
                type: "float",
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<double>(
                name: "LatitudOrigen",
                table: "Viajes",
                type: "float",
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<double>(
                name: "LongitudActualChofer",
                table: "Viajes",
                type: "float",
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<double>(
                name: "LongitudDestino",
                table: "Viajes",
                type: "float",
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<double>(
                name: "LongitudOrigen",
                table: "Viajes",
                type: "float",
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<DateTime>(
                name: "UltimaActualizacionGps",
                table: "Viajes",
                type: "datetime2",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<DateTime>(
                name: "UltimaConexionGps",
                table: "Choferes",
                type: "datetime2",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<double>(
                name: "UltimaLatitud",
                table: "Choferes",
                type: "float",
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<double>(
                name: "UltimaLongitud",
                table: "Choferes",
                type: "float",
                nullable: false,
                defaultValue: 0.0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LatitudActualChofer",
                table: "Viajes");

            migrationBuilder.DropColumn(
                name: "LatitudDestino",
                table: "Viajes");

            migrationBuilder.DropColumn(
                name: "LatitudOrigen",
                table: "Viajes");

            migrationBuilder.DropColumn(
                name: "LongitudActualChofer",
                table: "Viajes");

            migrationBuilder.DropColumn(
                name: "LongitudDestino",
                table: "Viajes");

            migrationBuilder.DropColumn(
                name: "LongitudOrigen",
                table: "Viajes");

            migrationBuilder.DropColumn(
                name: "UltimaActualizacionGps",
                table: "Viajes");

            migrationBuilder.DropColumn(
                name: "UltimaConexionGps",
                table: "Choferes");

            migrationBuilder.DropColumn(
                name: "UltimaLatitud",
                table: "Choferes");

            migrationBuilder.DropColumn(
                name: "UltimaLongitud",
                table: "Choferes");
        }
    }
}
