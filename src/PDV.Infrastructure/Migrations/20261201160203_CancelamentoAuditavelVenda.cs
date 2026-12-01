using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PDV.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CancelamentoAuditavelVenda : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "CanceladaEmUtc",
                table: "Vendas",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CanceladaPorId",
                table: "Vendas",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "JustificativaCancelamento",
                table: "Vendas",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Vendas_EmpresaId_CanceladaPorId",
                table: "Vendas",
                columns: new[] { "EmpresaId", "CanceladaPorId" });

            migrationBuilder.AddForeignKey(
                name: "FK_Vendas_Usuarios_EmpresaId_CanceladaPorId",
                table: "Vendas",
                columns: new[] { "EmpresaId", "CanceladaPorId" },
                principalTable: "Usuarios",
                principalColumns: new[] { "EmpresaId", "Id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Vendas_Usuarios_EmpresaId_CanceladaPorId",
                table: "Vendas");

            migrationBuilder.DropIndex(
                name: "IX_Vendas_EmpresaId_CanceladaPorId",
                table: "Vendas");

            migrationBuilder.DropColumn(
                name: "CanceladaEmUtc",
                table: "Vendas");

            migrationBuilder.DropColumn(
                name: "CanceladaPorId",
                table: "Vendas");

            migrationBuilder.DropColumn(
                name: "JustificativaCancelamento",
                table: "Vendas");
        }
    }
}
