using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PDV.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ModuloPromocoes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Promocoes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FilialId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Nome = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    TipoDesconto = table.Column<int>(type: "int", nullable: false),
                    ValorDesconto = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    DataInicioUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    DataFimUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Ativa = table.Column<bool>(type: "bit", nullable: false),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Promocoes", x => x.Id);
                    table.UniqueConstraint("AK_Promocoes_EmpresaId_Id", x => new { x.EmpresaId, x.Id });
                    table.ForeignKey(
                        name: "FK_Promocoes_Filiais_FilialId",
                        column: x => x.FilialId,
                        principalTable: "Filiais",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PromocoesCategorias",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PromocaoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CategoriaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PromocoesCategorias", x => x.Id);
                    table.UniqueConstraint("AK_PromocoesCategorias_EmpresaId_Id", x => new { x.EmpresaId, x.Id });
                    table.ForeignKey(
                        name: "FK_PromocoesCategorias_Categorias_EmpresaId_CategoriaId",
                        columns: x => new { x.EmpresaId, x.CategoriaId },
                        principalTable: "Categorias",
                        principalColumns: new[] { "EmpresaId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PromocoesCategorias_Promocoes_EmpresaId_PromocaoId",
                        columns: x => new { x.EmpresaId, x.PromocaoId },
                        principalTable: "Promocoes",
                        principalColumns: new[] { "EmpresaId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PromocoesProdutos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PromocaoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProdutoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PromocoesProdutos", x => x.Id);
                    table.UniqueConstraint("AK_PromocoesProdutos_EmpresaId_Id", x => new { x.EmpresaId, x.Id });
                    table.ForeignKey(
                        name: "FK_PromocoesProdutos_Produtos_EmpresaId_ProdutoId",
                        columns: x => new { x.EmpresaId, x.ProdutoId },
                        principalTable: "Produtos",
                        principalColumns: new[] { "EmpresaId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PromocoesProdutos_Promocoes_EmpresaId_PromocaoId",
                        columns: x => new { x.EmpresaId, x.PromocaoId },
                        principalTable: "Promocoes",
                        principalColumns: new[] { "EmpresaId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Promocoes_EmpresaId_Ativa_DataInicioUtc_DataFimUtc",
                table: "Promocoes",
                columns: new[] { "EmpresaId", "Ativa", "DataInicioUtc", "DataFimUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Promocoes_FilialId",
                table: "Promocoes",
                column: "FilialId");

            migrationBuilder.CreateIndex(
                name: "IX_PromocoesCategorias_EmpresaId_CategoriaId",
                table: "PromocoesCategorias",
                columns: new[] { "EmpresaId", "CategoriaId" });

            migrationBuilder.CreateIndex(
                name: "IX_PromocoesCategorias_EmpresaId_PromocaoId",
                table: "PromocoesCategorias",
                columns: new[] { "EmpresaId", "PromocaoId" });

            migrationBuilder.CreateIndex(
                name: "IX_PromocoesCategorias_PromocaoId_CategoriaId",
                table: "PromocoesCategorias",
                columns: new[] { "PromocaoId", "CategoriaId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PromocoesProdutos_EmpresaId_ProdutoId",
                table: "PromocoesProdutos",
                columns: new[] { "EmpresaId", "ProdutoId" });

            migrationBuilder.CreateIndex(
                name: "IX_PromocoesProdutos_EmpresaId_PromocaoId",
                table: "PromocoesProdutos",
                columns: new[] { "EmpresaId", "PromocaoId" });

            migrationBuilder.CreateIndex(
                name: "IX_PromocoesProdutos_PromocaoId_ProdutoId",
                table: "PromocoesProdutos",
                columns: new[] { "PromocaoId", "ProdutoId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PromocoesCategorias");

            migrationBuilder.DropTable(
                name: "PromocoesProdutos");

            migrationBuilder.DropTable(
                name: "Promocoes");
        }
    }
}
