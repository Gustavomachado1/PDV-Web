using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PDV.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ConfiguracaoPagamentoPorFilial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ConfiguracoesPagamentoFiliais",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FilialId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PermitePagamentoDividido = table.Column<bool>(type: "bit", nullable: false),
                    ExigeRecebidoDinheiro = table.Column<bool>(type: "bit", nullable: false),
                    ExigeRecebidoPix = table.Column<bool>(type: "bit", nullable: false),
                    ExigeRecebidoCredito = table.Column<bool>(type: "bit", nullable: false),
                    ExigeRecebidoDebito = table.Column<bool>(type: "bit", nullable: false),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConfiguracoesPagamentoFiliais", x => x.Id);
                    table.UniqueConstraint("AK_ConfiguracoesPagamentoFiliais_EmpresaId_FilialId_Id", x => new { x.EmpresaId, x.FilialId, x.Id });
                    table.ForeignKey(
                        name: "FK_ConfiguracoesPagamentoFiliais_Filiais_FilialId",
                        column: x => x.FilialId,
                        principalTable: "Filiais",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ConfiguracoesPagamentoFiliais_EmpresaId_FilialId",
                table: "ConfiguracoesPagamentoFiliais",
                columns: new[] { "EmpresaId", "FilialId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ConfiguracoesPagamentoFiliais_FilialId",
                table: "ConfiguracoesPagamentoFiliais",
                column: "FilialId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ConfiguracoesPagamentoFiliais");
        }
    }
}
