using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PDV.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SuspensaoRetomadaVenda : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DECLARE @Permissoes TABLE (
                    [Id] uniqueidentifier NOT NULL,
                    [Codigo] nvarchar(100) NOT NULL,
                    [Descricao] nvarchar(300) NOT NULL);
                INSERT INTO @Permissoes ([Id], [Codigo], [Descricao]) VALUES
                    ('c0000000-0000-7000-8000-000000000005', N'venda.suspender', N'Suspender vendas próprias'),
                    ('c0000000-0000-7000-8000-000000000006', N'venda.retomar', N'Retomar vendas próprias'),
                    ('c0000000-0000-7000-8000-000000000007', N'venda.suspensa.consultar', N'Consultar vendas suspensas próprias');

                INSERT INTO [Permissoes] ([Id], [Codigo], [Descricao], [CriadoEmUtc])
                SELECT nova.[Id], nova.[Codigo], nova.[Descricao], SYSUTCDATETIME()
                FROM @Permissoes AS nova
                WHERE NOT EXISTS (SELECT 1 FROM [Permissoes] AS atual WHERE atual.[Codigo] = nova.[Codigo]);

                INSERT INTO [PerfisPermissoes] ([Id], [EmpresaId], [PerfilId], [PermissaoId], [CriadoEmUtc])
                SELECT NEWID(), perfil.[EmpresaId], perfil.[Id], permissao.[Id], SYSUTCDATETIME()
                FROM [Perfis] AS perfil
                CROSS JOIN [Permissoes] AS permissao
                WHERE permissao.[Codigo] IN (N'venda.suspender', N'venda.retomar', N'venda.suspensa.consultar')
                  AND perfil.[Tipo] IN (1, 2, 3)
                  AND NOT EXISTS (
                    SELECT 1 FROM [PerfisPermissoes] AS existente
                    WHERE existente.[PerfilId] = perfil.[Id]
                      AND existente.[PermissaoId] = permissao.[Id]);
                """);

            migrationBuilder.DropIndex(
                name: "IX_Vendas_EmpresaId_FilialId_OperacaoCaixaId",
                table: "Vendas");

            migrationBuilder.AddColumn<DateTime>(
                name: "SuspensaEmUtc",
                table: "Vendas",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Vendas_EmpresaId_FilialId_OperacaoCaixaId",
                table: "Vendas",
                columns: new[] { "EmpresaId", "FilialId", "OperacaoCaixaId" },
                unique: true,
                filter: "[Status] = 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Vendas_EmpresaId_FilialId_OperacaoCaixaId",
                table: "Vendas");

            migrationBuilder.DropColumn(
                name: "SuspensaEmUtc",
                table: "Vendas");

            migrationBuilder.CreateIndex(
                name: "IX_Vendas_EmpresaId_FilialId_OperacaoCaixaId",
                table: "Vendas",
                columns: new[] { "EmpresaId", "FilialId", "OperacaoCaixaId" });
        }
    }
}
