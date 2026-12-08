using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PDV.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ValesTroca : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "LimiteValesTrocaPorVenda",
                table: "PoliticasDevolucao",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<bool>(
                name: "PermiteUsoParcialValeTroca",
                table: "PoliticasDevolucao",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "ValidadeValeTrocaDias",
                table: "PoliticasDevolucao",
                type: "int",
                nullable: false,
                defaultValue: 180);

            migrationBuilder.AddColumn<Guid>(
                name: "ValeTrocaId",
                table: "PagamentosVenda",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ValeTrocaId",
                table: "PagamentosDevolucoesVendas",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ValesTroca",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FilialEmissaoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DevolucaoVendaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClienteId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ValeOrigemId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Codigo = table.Column<string>(type: "varchar(16)", unicode: false, maxLength: 16, nullable: false),
                    Saldo = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    EmitidoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ValidoAteUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Situacao = table.Column<int>(type: "int", nullable: false),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ValesTroca", x => x.Id);
                    table.UniqueConstraint("AK_ValesTroca_EmpresaId_Id", x => new { x.EmpresaId, x.Id });
                    table.CheckConstraint("CK_ValesTroca_Saldo", "[Saldo] >= 0");
                    table.ForeignKey(
                        name: "FK_ValesTroca_Clientes_EmpresaId_ClienteId",
                        columns: x => new { x.EmpresaId, x.ClienteId },
                        principalTable: "Clientes",
                        principalColumns: new[] { "EmpresaId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ValesTroca_DevolucoesVendas_EmpresaId_FilialEmissaoId_DevolucaoVendaId",
                        columns: x => new { x.EmpresaId, x.FilialEmissaoId, x.DevolucaoVendaId },
                        principalTable: "DevolucoesVendas",
                        principalColumns: new[] { "EmpresaId", "FilialId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ValesTroca_Filiais_FilialEmissaoId",
                        column: x => x.FilialEmissaoId,
                        principalTable: "Filiais",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ValesTroca_ValesTroca_EmpresaId_ValeOrigemId",
                        columns: x => new { x.EmpresaId, x.ValeOrigemId },
                        principalTable: "ValesTroca",
                        principalColumns: new[] { "EmpresaId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MovimentosValesTroca",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ValeTrocaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VendaId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DevolucaoVendaId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OperacaoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Tipo = table.Column<int>(type: "int", nullable: false),
                    Valor = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    SaldoAnterior = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    SaldoResultante = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    OcorridoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MovimentosValesTroca", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MovimentosValesTroca_Usuarios_EmpresaId_UsuarioId",
                        columns: x => new { x.EmpresaId, x.UsuarioId },
                        principalTable: "Usuarios",
                        principalColumns: new[] { "EmpresaId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MovimentosValesTroca_ValesTroca_EmpresaId_ValeTrocaId",
                        columns: x => new { x.EmpresaId, x.ValeTrocaId },
                        principalTable: "ValesTroca",
                        principalColumns: new[] { "EmpresaId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_PoliticasDevolucao_LimiteValesTrocaPorVenda",
                table: "PoliticasDevolucao",
                sql: "[LimiteValesTrocaPorVenda] BETWEEN 1 AND 4");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PoliticasDevolucao_ValidadeValeTrocaDias",
                table: "PoliticasDevolucao",
                sql: "[ValidadeValeTrocaDias] BETWEEN 1 AND 3650");

            migrationBuilder.CreateIndex(
                name: "IX_PagamentosVenda_EmpresaId_ValeTrocaId",
                table: "PagamentosVenda",
                columns: new[] { "EmpresaId", "ValeTrocaId" });

            migrationBuilder.CreateIndex(
                name: "IX_PagamentosDevolucoesVendas_EmpresaId_ValeTrocaId",
                table: "PagamentosDevolucoesVendas",
                columns: new[] { "EmpresaId", "ValeTrocaId" });

            migrationBuilder.CreateIndex(
                name: "IX_MovimentosValesTroca_EmpresaId_UsuarioId",
                table: "MovimentosValesTroca",
                columns: new[] { "EmpresaId", "UsuarioId" });

            migrationBuilder.CreateIndex(
                name: "IX_MovimentosValesTroca_EmpresaId_ValeTrocaId_OcorridoEmUtc",
                table: "MovimentosValesTroca",
                columns: new[] { "EmpresaId", "ValeTrocaId", "OcorridoEmUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_MovimentosValesTroca_EmpresaId_ValeTrocaId_OperacaoId_Tipo",
                table: "MovimentosValesTroca",
                columns: new[] { "EmpresaId", "ValeTrocaId", "OperacaoId", "Tipo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ValesTroca_Codigo",
                table: "ValesTroca",
                column: "Codigo",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ValesTroca_EmpresaId_ClienteId_ValidoAteUtc",
                table: "ValesTroca",
                columns: new[] { "EmpresaId", "ClienteId", "ValidoAteUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ValesTroca_EmpresaId_DevolucaoVendaId",
                table: "ValesTroca",
                columns: new[] { "EmpresaId", "DevolucaoVendaId" });

            migrationBuilder.CreateIndex(
                name: "IX_ValesTroca_EmpresaId_FilialEmissaoId_DevolucaoVendaId",
                table: "ValesTroca",
                columns: new[] { "EmpresaId", "FilialEmissaoId", "DevolucaoVendaId" });

            migrationBuilder.CreateIndex(
                name: "IX_ValesTroca_EmpresaId_ValeOrigemId",
                table: "ValesTroca",
                columns: new[] { "EmpresaId", "ValeOrigemId" });

            migrationBuilder.CreateIndex(
                name: "IX_ValesTroca_FilialEmissaoId",
                table: "ValesTroca",
                column: "FilialEmissaoId");

            migrationBuilder.AddForeignKey(
                name: "FK_PagamentosDevolucoesVendas_ValesTroca_EmpresaId_ValeTrocaId",
                table: "PagamentosDevolucoesVendas",
                columns: new[] { "EmpresaId", "ValeTrocaId" },
                principalTable: "ValesTroca",
                principalColumns: new[] { "EmpresaId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_PagamentosVenda_ValesTroca_EmpresaId_ValeTrocaId",
                table: "PagamentosVenda",
                columns: new[] { "EmpresaId", "ValeTrocaId" },
                principalTable: "ValesTroca",
                principalColumns: new[] { "EmpresaId", "Id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PagamentosDevolucoesVendas_ValesTroca_EmpresaId_ValeTrocaId",
                table: "PagamentosDevolucoesVendas");

            migrationBuilder.DropForeignKey(
                name: "FK_PagamentosVenda_ValesTroca_EmpresaId_ValeTrocaId",
                table: "PagamentosVenda");

            migrationBuilder.DropTable(
                name: "MovimentosValesTroca");

            migrationBuilder.DropTable(
                name: "ValesTroca");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PoliticasDevolucao_LimiteValesTrocaPorVenda",
                table: "PoliticasDevolucao");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PoliticasDevolucao_ValidadeValeTrocaDias",
                table: "PoliticasDevolucao");

            migrationBuilder.DropIndex(
                name: "IX_PagamentosVenda_EmpresaId_ValeTrocaId",
                table: "PagamentosVenda");

            migrationBuilder.DropIndex(
                name: "IX_PagamentosDevolucoesVendas_EmpresaId_ValeTrocaId",
                table: "PagamentosDevolucoesVendas");

            migrationBuilder.DropColumn(
                name: "LimiteValesTrocaPorVenda",
                table: "PoliticasDevolucao");

            migrationBuilder.DropColumn(
                name: "PermiteUsoParcialValeTroca",
                table: "PoliticasDevolucao");

            migrationBuilder.DropColumn(
                name: "ValidadeValeTrocaDias",
                table: "PoliticasDevolucao");

            migrationBuilder.DropColumn(
                name: "ValeTrocaId",
                table: "PagamentosVenda");

            migrationBuilder.DropColumn(
                name: "ValeTrocaId",
                table: "PagamentosDevolucoesVendas");
        }
    }
}
