using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PDV.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ConclusaoVendaParaRelatorios : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "FinalizadaEmUtc",
                table: "Vendas",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Vendas_EmpresaId_FilialId_FinalizadaEmUtc",
                table: "Vendas",
                columns: new[] { "EmpresaId", "FilialId", "FinalizadaEmUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Vendas_EmpresaId_FilialId_FinalizadaEmUtc",
                table: "Vendas");

            migrationBuilder.DropColumn(
                name: "FinalizadaEmUtc",
                table: "Vendas");
        }
    }
}
