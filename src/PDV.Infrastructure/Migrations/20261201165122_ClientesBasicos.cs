using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PDV.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ClientesBasicos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ClienteId",
                table: "Vendas",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Clientes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Nome = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    Documento = table.Column<string>(type: "nvarchar(14)", maxLength: 14, nullable: true),
                    Telefone = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    Email = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: true),
                    Ativo = table.Column<bool>(type: "bit", nullable: false),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Clientes", x => x.Id);
                    table.UniqueConstraint("AK_Clientes_EmpresaId_Id", x => new { x.EmpresaId, x.Id });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Vendas_EmpresaId_ClienteId",
                table: "Vendas",
                columns: new[] { "EmpresaId", "ClienteId" });

            migrationBuilder.CreateIndex(
                name: "IX_Clientes_EmpresaId_Documento",
                table: "Clientes",
                columns: new[] { "EmpresaId", "Documento" },
                unique: true,
                filter: "[Documento] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Clientes_EmpresaId_Nome",
                table: "Clientes",
                columns: new[] { "EmpresaId", "Nome" });

            migrationBuilder.AddForeignKey(
                name: "FK_Vendas_Clientes_EmpresaId_ClienteId",
                table: "Vendas",
                columns: new[] { "EmpresaId", "ClienteId" },
                principalTable: "Clientes",
                principalColumns: new[] { "EmpresaId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM [Empresas])
                BEGIN
                    IF NOT EXISTS (SELECT 1 FROM [Permissoes] WHERE [Codigo] = N'clientes.consultar')
                        INSERT INTO [Permissoes] ([Id], [Codigo], [Descricao], [CriadoEmUtc])
                        VALUES (NEWID(), N'clientes.consultar', N'Consultar clientes e histórico de compras', SYSUTCDATETIME());
                    IF NOT EXISTS (SELECT 1 FROM [Permissoes] WHERE [Codigo] = N'clientes.gerenciar')
                        INSERT INTO [Permissoes] ([Id], [Codigo], [Descricao], [CriadoEmUtc])
                        VALUES (NEWID(), N'clientes.gerenciar', N'Cadastrar e atualizar clientes', SYSUTCDATETIME());

                    INSERT INTO [PerfisPermissoes] ([Id], [EmpresaId], [PerfilId], [PermissaoId], [CriadoEmUtc])
                    SELECT NEWID(), perfil.[EmpresaId], perfil.[Id], permissao.[Id], SYSUTCDATETIME()
                    FROM [Perfis] AS perfil CROSS JOIN [Permissoes] AS permissao
                    WHERE ((perfil.[Tipo] IN (1, 2) AND permissao.[Codigo] IN (N'clientes.consultar', N'clientes.gerenciar'))
                        OR (perfil.[Tipo] IN (3, 4) AND permissao.[Codigo] = N'clientes.consultar'))
                      AND NOT EXISTS (SELECT 1 FROM [PerfisPermissoes] AS existente
                          WHERE existente.[PerfilId] = perfil.[Id] AND existente.[PermissaoId] = permissao.[Id]);
                END
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE usuarioPermissao FROM [UsuariosPermissoes] AS usuarioPermissao
                INNER JOIN [Permissoes] AS permissao ON permissao.[Id] = usuarioPermissao.[PermissaoId]
                WHERE permissao.[Codigo] IN (N'clientes.consultar', N'clientes.gerenciar');
                DELETE perfilPermissao FROM [PerfisPermissoes] AS perfilPermissao
                INNER JOIN [Permissoes] AS permissao ON permissao.[Id] = perfilPermissao.[PermissaoId]
                WHERE permissao.[Codigo] IN (N'clientes.consultar', N'clientes.gerenciar');
                DELETE FROM [Permissoes] WHERE [Codigo] IN (N'clientes.consultar', N'clientes.gerenciar');
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_Vendas_Clientes_EmpresaId_ClienteId",
                table: "Vendas");

            migrationBuilder.DropTable(
                name: "Clientes");

            migrationBuilder.DropIndex(
                name: "IX_Vendas_EmpresaId_ClienteId",
                table: "Vendas");

            migrationBuilder.DropColumn(
                name: "ClienteId",
                table: "Vendas");
        }
    }
}
