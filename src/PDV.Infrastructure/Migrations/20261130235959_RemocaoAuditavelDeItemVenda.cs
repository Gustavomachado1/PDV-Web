using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PDV.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class RemocaoAuditavelDeItemVenda : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DECLARE @PermissaoId uniqueidentifier = 'c0000000-0000-7000-8000-000000000004';
                IF NOT EXISTS (SELECT 1 FROM [Permissoes] WHERE [Codigo] = N'venda.item.remover')
                    INSERT INTO [Permissoes] ([Id], [Codigo], [Descricao], [CriadoEmUtc])
                    VALUES (@PermissaoId, N'venda.item.remover', N'Remover itens de vendas em andamento', SYSUTCDATETIME());

                INSERT INTO [PerfisPermissoes] ([Id], [EmpresaId], [PerfilId], [PermissaoId], [CriadoEmUtc])
                SELECT NEWID(), perfil.[EmpresaId], perfil.[Id], permissao.[Id], SYSUTCDATETIME()
                FROM [Perfis] AS perfil
                CROSS JOIN [Permissoes] AS permissao
                WHERE perfil.[Tipo] IN (1, 2)
                  AND permissao.[Codigo] = N'venda.item.remover'
                  AND NOT EXISTS (
                    SELECT 1 FROM [PerfisPermissoes] AS existente
                    WHERE existente.[PerfilId] = perfil.[Id]
                      AND existente.[PermissaoId] = permissao.[Id]);
                """);

            migrationBuilder.AddColumn<Guid>(
                name: "AutorizacaoOperacaoId",
                table: "ItensVenda",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AutorizadorId",
                table: "ItensVenda",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "JustificativaRemocao",
                table: "ItensVenda",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "Removido",
                table: "ItensVenda",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "RemovidoEmUtc",
                table: "ItensVenda",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RemovidoPorId",
                table: "ItensVenda",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ItensVenda_EmpresaId_AutorizacaoOperacaoId",
                table: "ItensVenda",
                columns: new[] { "EmpresaId", "AutorizacaoOperacaoId" });

            migrationBuilder.CreateIndex(
                name: "IX_ItensVenda_EmpresaId_AutorizadorId",
                table: "ItensVenda",
                columns: new[] { "EmpresaId", "AutorizadorId" });

            migrationBuilder.CreateIndex(
                name: "IX_ItensVenda_EmpresaId_RemovidoPorId",
                table: "ItensVenda",
                columns: new[] { "EmpresaId", "RemovidoPorId" });

            migrationBuilder.AddForeignKey(
                name: "FK_ItensVenda_Autorizacoes_EmpresaId_AutorizacaoOperacaoId",
                table: "ItensVenda",
                columns: new[] { "EmpresaId", "AutorizacaoOperacaoId" },
                principalTable: "Autorizacoes",
                principalColumns: new[] { "EmpresaId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ItensVenda_Usuarios_EmpresaId_AutorizadorId",
                table: "ItensVenda",
                columns: new[] { "EmpresaId", "AutorizadorId" },
                principalTable: "Usuarios",
                principalColumns: new[] { "EmpresaId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ItensVenda_Usuarios_EmpresaId_RemovidoPorId",
                table: "ItensVenda",
                columns: new[] { "EmpresaId", "RemovidoPorId" },
                principalTable: "Usuarios",
                principalColumns: new[] { "EmpresaId", "Id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ItensVenda_Autorizacoes_EmpresaId_AutorizacaoOperacaoId",
                table: "ItensVenda");

            migrationBuilder.DropForeignKey(
                name: "FK_ItensVenda_Usuarios_EmpresaId_AutorizadorId",
                table: "ItensVenda");

            migrationBuilder.DropForeignKey(
                name: "FK_ItensVenda_Usuarios_EmpresaId_RemovidoPorId",
                table: "ItensVenda");

            migrationBuilder.DropIndex(
                name: "IX_ItensVenda_EmpresaId_AutorizacaoOperacaoId",
                table: "ItensVenda");

            migrationBuilder.DropIndex(
                name: "IX_ItensVenda_EmpresaId_AutorizadorId",
                table: "ItensVenda");

            migrationBuilder.DropIndex(
                name: "IX_ItensVenda_EmpresaId_RemovidoPorId",
                table: "ItensVenda");

            migrationBuilder.DropColumn(
                name: "AutorizacaoOperacaoId",
                table: "ItensVenda");

            migrationBuilder.DropColumn(
                name: "AutorizadorId",
                table: "ItensVenda");

            migrationBuilder.DropColumn(
                name: "JustificativaRemocao",
                table: "ItensVenda");

            migrationBuilder.DropColumn(
                name: "Removido",
                table: "ItensVenda");

            migrationBuilder.DropColumn(
                name: "RemovidoEmUtc",
                table: "ItensVenda");

            migrationBuilder.DropColumn(
                name: "RemovidoPorId",
                table: "ItensVenda");
        }
    }
}
