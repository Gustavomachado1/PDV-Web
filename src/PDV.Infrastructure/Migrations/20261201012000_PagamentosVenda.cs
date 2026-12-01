using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using PDV.Infrastructure;

#nullable disable

namespace PDV.Infrastructure.Migrations;

[DbContext(typeof(PdvDbContext))]
[Migration("20261201012000_PagamentosVenda")]
public partial class PagamentosVenda : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "PagamentosVenda",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                FilialId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                VendaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Forma = table.Column<int>(type: "int", nullable: false),
                Valor = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                ValorRecebido = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PagamentosVenda", x => x.Id);
                table.ForeignKey("FK_PagamentosVenda_Vendas_EmpresaId_FilialId_VendaId",
                    x => new { x.EmpresaId, x.FilialId, x.VendaId }, principalTable: "Vendas",
                    principalColumns: new[] { "EmpresaId", "FilialId", "Id" }, onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(name: "IX_PagamentosVenda_EmpresaId_FilialId_VendaId",
            table: "PagamentosVenda", columns: new[] { "EmpresaId", "FilialId", "VendaId" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
        => migrationBuilder.DropTable(name: "PagamentosVenda");
}
