using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PDV.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CarrinhoPersistente : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Vendas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FilialId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OperacaoCaixaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OperadorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    IniciadaEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Vendas", x => x.Id);
                    table.UniqueConstraint("AK_Vendas_EmpresaId_FilialId_Id", x => new { x.EmpresaId, x.FilialId, x.Id });
                    table.ForeignKey(
                        name: "FK_Vendas_OperacoesCaixa_EmpresaId_FilialId_OperacaoCaixaId",
                        columns: x => new { x.EmpresaId, x.FilialId, x.OperacaoCaixaId },
                        principalTable: "OperacoesCaixa",
                        principalColumns: new[] { "EmpresaId", "FilialId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Vendas_Usuarios_EmpresaId_OperadorId",
                        columns: x => new { x.EmpresaId, x.OperadorId },
                        principalTable: "Usuarios",
                        principalColumns: new[] { "EmpresaId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ItensVenda",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FilialId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VendaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProdutoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DescricaoProduto = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    UnidadeMedida = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Quantidade = table.Column<decimal>(type: "decimal(18,6)", precision: 18, scale: 6, nullable: false),
                    PrecoUnitario = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Subtotal = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ItensVenda", x => x.Id);
                    table.UniqueConstraint("AK_ItensVenda_EmpresaId_FilialId_Id", x => new { x.EmpresaId, x.FilialId, x.Id });
                    table.ForeignKey(
                        name: "FK_ItensVenda_Produtos_EmpresaId_ProdutoId",
                        columns: x => new { x.EmpresaId, x.ProdutoId },
                        principalTable: "Produtos",
                        principalColumns: new[] { "EmpresaId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ItensVenda_Vendas_EmpresaId_FilialId_VendaId",
                        columns: x => new { x.EmpresaId, x.FilialId, x.VendaId },
                        principalTable: "Vendas",
                        principalColumns: new[] { "EmpresaId", "FilialId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ItensVenda_EmpresaId_FilialId_VendaId",
                table: "ItensVenda",
                columns: new[] { "EmpresaId", "FilialId", "VendaId" });

            migrationBuilder.CreateIndex(
                name: "IX_ItensVenda_EmpresaId_ProdutoId",
                table: "ItensVenda",
                columns: new[] { "EmpresaId", "ProdutoId" });

            migrationBuilder.CreateIndex(
                name: "IX_Vendas_EmpresaId_FilialId_OperacaoCaixaId",
                table: "Vendas",
                columns: new[] { "EmpresaId", "FilialId", "OperacaoCaixaId" });

            migrationBuilder.CreateIndex(
                name: "IX_Vendas_EmpresaId_OperacaoCaixaId_Status",
                table: "Vendas",
                columns: new[] { "EmpresaId", "OperacaoCaixaId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Vendas_EmpresaId_OperadorId",
                table: "Vendas",
                columns: new[] { "EmpresaId", "OperadorId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ItensVenda");

            migrationBuilder.DropTable(
                name: "Vendas");
        }
    }
}
