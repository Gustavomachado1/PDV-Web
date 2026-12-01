using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PDV.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PoliticaDevolucaoConfiguravel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ForaDoPrazo",
                table: "DevolucoesVendas",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "JustificativaForaDoPrazo",
                table: "DevolucoesVendas",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PoliticasDevolucao",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PrazoDias = table.Column<int>(type: "int", nullable: false),
                    PermiteForaDoPrazo = table.Column<bool>(type: "bit", nullable: false),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PoliticasDevolucao", x => x.Id);
                    table.CheckConstraint("CK_PoliticasDevolucao_PrazoDias", "[PrazoDias] BETWEEN 1 AND 365");
                });

            migrationBuilder.CreateIndex(
                name: "IX_PoliticasDevolucao_EmpresaId",
                table: "PoliticasDevolucao",
                column: "EmpresaId",
                unique: true);

            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM [Empresas])
                BEGIN
                    IF NOT EXISTS (SELECT 1 FROM [Permissoes] WHERE [Codigo] = N'devolucao.politica.gerenciar')
                        INSERT INTO [Permissoes] ([Id], [Codigo], [Descricao], [CriadoEmUtc])
                        VALUES (NEWID(), N'devolucao.politica.gerenciar', N'Configurar política de devoluções', SYSUTCDATETIME());
                    IF NOT EXISTS (SELECT 1 FROM [Permissoes] WHERE [Codigo] = N'venda.devolver.fora.prazo')
                        INSERT INTO [Permissoes] ([Id], [Codigo], [Descricao], [CriadoEmUtc])
                        VALUES (NEWID(), N'venda.devolver.fora.prazo', N'Autorizar devoluções fora do prazo configurado', SYSUTCDATETIME());

                    INSERT INTO [PerfisPermissoes] ([Id], [EmpresaId], [PerfilId], [PermissaoId], [CriadoEmUtc])
                    SELECT NEWID(), perfil.[EmpresaId], perfil.[Id], permissao.[Id], SYSUTCDATETIME()
                    FROM [Perfis] AS perfil CROSS JOIN [Permissoes] AS permissao
                    WHERE perfil.[Tipo] = 2 AND permissao.[Codigo] IN (N'devolucao.politica.gerenciar', N'venda.devolver.fora.prazo')
                      AND NOT EXISTS (SELECT 1 FROM [PerfisPermissoes] AS existente
                          WHERE existente.[PerfilId] = perfil.[Id] AND existente.[PermissaoId] = permissao.[Id]);

                    INSERT INTO [PoliticasDevolucao] ([Id], [EmpresaId], [PrazoDias], [PermiteForaDoPrazo], [CriadoEmUtc])
                    SELECT NEWID(), empresa.[Id], 30, 0, SYSUTCDATETIME()
                    FROM [Empresas] AS empresa
                    WHERE NOT EXISTS (SELECT 1 FROM [PoliticasDevolucao] AS existente WHERE existente.[EmpresaId] = empresa.[Id]);
                END
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE usuarioPermissao FROM [UsuariosPermissoes] AS usuarioPermissao
                INNER JOIN [Permissoes] AS permissao ON permissao.[Id] = usuarioPermissao.[PermissaoId]
                WHERE permissao.[Codigo] IN (N'devolucao.politica.gerenciar', N'venda.devolver.fora.prazo');
                DELETE perfilPermissao FROM [PerfisPermissoes] AS perfilPermissao
                INNER JOIN [Permissoes] AS permissao ON permissao.[Id] = perfilPermissao.[PermissaoId]
                WHERE permissao.[Codigo] IN (N'devolucao.politica.gerenciar', N'venda.devolver.fora.prazo');
                DELETE FROM [Permissoes] WHERE [Codigo] IN (N'devolucao.politica.gerenciar', N'venda.devolver.fora.prazo');
                """);
            migrationBuilder.DropTable(
                name: "PoliticasDevolucao");

            migrationBuilder.DropColumn(
                name: "ForaDoPrazo",
                table: "DevolucoesVendas");

            migrationBuilder.DropColumn(
                name: "JustificativaForaDoPrazo",
                table: "DevolucoesVendas");
        }
    }
}
