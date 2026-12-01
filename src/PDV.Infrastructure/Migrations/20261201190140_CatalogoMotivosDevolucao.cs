using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PDV.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CatalogoMotivosDevolucao : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "MotivoDevolucaoId",
                table: "DevolucoesVendas",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MotivosDevolucao",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Nome = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Padrao = table.Column<bool>(type: "bit", nullable: false),
                    Ativo = table.Column<bool>(type: "bit", nullable: false),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MotivosDevolucao", x => x.Id);
                    table.UniqueConstraint("AK_MotivosDevolucao_EmpresaId_Id", x => new { x.EmpresaId, x.Id });
                });

            migrationBuilder.CreateIndex(
                name: "IX_DevolucoesVendas_EmpresaId_MotivoDevolucaoId",
                table: "DevolucoesVendas",
                columns: new[] { "EmpresaId", "MotivoDevolucaoId" });

            migrationBuilder.CreateIndex(
                name: "IX_MotivosDevolucao_EmpresaId_Nome",
                table: "MotivosDevolucao",
                columns: new[] { "EmpresaId", "Nome" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_DevolucoesVendas_MotivosDevolucao_EmpresaId_MotivoDevolucaoId",
                table: "DevolucoesVendas",
                columns: new[] { "EmpresaId", "MotivoDevolucaoId" },
                principalTable: "MotivosDevolucao",
                principalColumns: new[] { "EmpresaId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM [Empresas])
                BEGIN
                    IF NOT EXISTS (SELECT 1 FROM [Permissoes] WHERE [Codigo] = N'devolucao.motivos.gerenciar')
                        INSERT INTO [Permissoes] ([Id], [Codigo], [Descricao], [CriadoEmUtc])
                        VALUES (NEWID(), N'devolucao.motivos.gerenciar', N'Gerenciar motivos personalizados de devolução', SYSUTCDATETIME());

                    INSERT INTO [PerfisPermissoes] ([Id], [EmpresaId], [PerfilId], [PermissaoId], [CriadoEmUtc])
                    SELECT NEWID(), perfil.[EmpresaId], perfil.[Id], permissao.[Id], SYSUTCDATETIME()
                    FROM [Perfis] AS perfil CROSS JOIN [Permissoes] AS permissao
                    WHERE perfil.[Tipo] = 2 AND permissao.[Codigo] = N'devolucao.motivos.gerenciar'
                      AND NOT EXISTS (SELECT 1 FROM [PerfisPermissoes] AS existente
                          WHERE existente.[PerfilId] = perfil.[Id] AND existente.[PermissaoId] = permissao.[Id]);

                    INSERT INTO [MotivosDevolucao] ([Id], [EmpresaId], [Nome], [Padrao], [Ativo], [CriadoEmUtc])
                    SELECT NEWID(), empresa.[Id], motivo.[Nome], 1, 1, SYSUTCDATETIME()
                    FROM [Empresas] AS empresa
                    CROSS JOIN (VALUES
                        (N'Produto com defeito'),
                        (N'Produto diferente do pedido'),
                        (N'Desistência da compra'),
                        (N'Troca de tamanho ou modelo'),
                        (N'Outro motivo')) AS motivo([Nome])
                    WHERE NOT EXISTS (SELECT 1 FROM [MotivosDevolucao] AS existente
                        WHERE existente.[EmpresaId] = empresa.[Id] AND existente.[Nome] = motivo.[Nome]);
                END
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE usuarioPermissao FROM [UsuariosPermissoes] AS usuarioPermissao
                INNER JOIN [Permissoes] AS permissao ON permissao.[Id] = usuarioPermissao.[PermissaoId]
                WHERE permissao.[Codigo] = N'devolucao.motivos.gerenciar';
                DELETE perfilPermissao FROM [PerfisPermissoes] AS perfilPermissao
                INNER JOIN [Permissoes] AS permissao ON permissao.[Id] = perfilPermissao.[PermissaoId]
                WHERE permissao.[Codigo] = N'devolucao.motivos.gerenciar';
                DELETE FROM [Permissoes] WHERE [Codigo] = N'devolucao.motivos.gerenciar';
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_DevolucoesVendas_MotivosDevolucao_EmpresaId_MotivoDevolucaoId",
                table: "DevolucoesVendas");

            migrationBuilder.DropTable(
                name: "MotivosDevolucao");

            migrationBuilder.DropIndex(
                name: "IX_DevolucoesVendas_EmpresaId_MotivoDevolucaoId",
                table: "DevolucoesVendas");

            migrationBuilder.DropColumn(
                name: "MotivoDevolucaoId",
                table: "DevolucoesVendas");
        }
    }
}
