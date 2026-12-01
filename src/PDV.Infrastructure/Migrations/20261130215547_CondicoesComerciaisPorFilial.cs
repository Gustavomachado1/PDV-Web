using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PDV.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CondicoesComerciaisPorFilial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CondicoesComerciaisProdutos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FilialId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProdutoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CustoMedio = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    UltimoCustoAquisicao = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    MarkupPercentual = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    PrecoVenda = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CondicoesComerciaisProdutos", x => x.Id);
                    table.UniqueConstraint("AK_CondicoesComerciaisProdutos_EmpresaId_FilialId_Id", x => new { x.EmpresaId, x.FilialId, x.Id });
                    table.ForeignKey(
                        name: "FK_CondicoesComerciaisProdutos_Filiais_FilialId",
                        column: x => x.FilialId,
                        principalTable: "Filiais",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CondicoesComerciaisProdutos_Produtos_EmpresaId_ProdutoId",
                        columns: x => new { x.EmpresaId, x.ProdutoId },
                        principalTable: "Produtos",
                        principalColumns: new[] { "EmpresaId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CondicoesComerciaisProdutos_EmpresaId_FilialId_ProdutoId",
                table: "CondicoesComerciaisProdutos",
                columns: new[] { "EmpresaId", "FilialId", "ProdutoId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CondicoesComerciaisProdutos_EmpresaId_ProdutoId",
                table: "CondicoesComerciaisProdutos",
                columns: new[] { "EmpresaId", "ProdutoId" });

            migrationBuilder.CreateIndex(
                name: "IX_CondicoesComerciaisProdutos_FilialId",
                table: "CondicoesComerciaisProdutos",
                column: "FilialId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CondicoesComerciaisProdutos");
        }
    }
}
