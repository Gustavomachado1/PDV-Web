using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PDV.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class DevolucoesParciais : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DevolucoesVendas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FilialId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VendaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OperacaoCaixaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Motivo = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    DevolvidaEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EstornoFinanceiroConfirmado = table.Column<bool>(type: "bit", nullable: false),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DevolucoesVendas", x => x.Id);
                    table.UniqueConstraint("AK_DevolucoesVendas_EmpresaId_FilialId_Id", x => new { x.EmpresaId, x.FilialId, x.Id });
                    table.ForeignKey(
                        name: "FK_DevolucoesVendas_OperacoesCaixa_EmpresaId_FilialId_OperacaoCaixaId",
                        columns: x => new { x.EmpresaId, x.FilialId, x.OperacaoCaixaId },
                        principalTable: "OperacoesCaixa",
                        principalColumns: new[] { "EmpresaId", "FilialId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DevolucoesVendas_Vendas_EmpresaId_FilialId_VendaId",
                        columns: x => new { x.EmpresaId, x.FilialId, x.VendaId },
                        principalTable: "Vendas",
                        principalColumns: new[] { "EmpresaId", "FilialId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ItensDevolucoesVendas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FilialId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DevolucaoVendaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ItemVendaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProdutoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DescricaoProduto = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Quantidade = table.Column<decimal>(type: "decimal(18,6)", precision: 18, scale: 6, nullable: false),
                    PrecoUnitario = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Subtotal = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Destino = table.Column<int>(type: "int", nullable: false),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ItensDevolucoesVendas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ItensDevolucoesVendas_DevolucoesVendas_EmpresaId_FilialId_DevolucaoVendaId",
                        columns: x => new { x.EmpresaId, x.FilialId, x.DevolucaoVendaId },
                        principalTable: "DevolucoesVendas",
                        principalColumns: new[] { "EmpresaId", "FilialId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ItensDevolucoesVendas_ItensVenda_EmpresaId_FilialId_ItemVendaId",
                        columns: x => new { x.EmpresaId, x.FilialId, x.ItemVendaId },
                        principalTable: "ItensVenda",
                        principalColumns: new[] { "EmpresaId", "FilialId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PagamentosDevolucoesVendas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FilialId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DevolucaoVendaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Forma = table.Column<int>(type: "int", nullable: false),
                    Valor = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    EstornoExternoConfirmado = table.Column<bool>(type: "bit", nullable: false),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PagamentosDevolucoesVendas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PagamentosDevolucoesVendas_DevolucoesVendas_EmpresaId_FilialId_DevolucaoVendaId",
                        columns: x => new { x.EmpresaId, x.FilialId, x.DevolucaoVendaId },
                        principalTable: "DevolucoesVendas",
                        principalColumns: new[] { "EmpresaId", "FilialId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DevolucoesVendas_EmpresaId_FilialId_OperacaoCaixaId",
                table: "DevolucoesVendas",
                columns: new[] { "EmpresaId", "FilialId", "OperacaoCaixaId" });

            migrationBuilder.CreateIndex(
                name: "IX_DevolucoesVendas_EmpresaId_FilialId_VendaId",
                table: "DevolucoesVendas",
                columns: new[] { "EmpresaId", "FilialId", "VendaId" });

            migrationBuilder.CreateIndex(
                name: "IX_DevolucoesVendas_EmpresaId_VendaId_DevolvidaEmUtc",
                table: "DevolucoesVendas",
                columns: new[] { "EmpresaId", "VendaId", "DevolvidaEmUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ItensDevolucoesVendas_EmpresaId_FilialId_DevolucaoVendaId",
                table: "ItensDevolucoesVendas",
                columns: new[] { "EmpresaId", "FilialId", "DevolucaoVendaId" });

            migrationBuilder.CreateIndex(
                name: "IX_ItensDevolucoesVendas_EmpresaId_FilialId_ItemVendaId",
                table: "ItensDevolucoesVendas",
                columns: new[] { "EmpresaId", "FilialId", "ItemVendaId" });

            migrationBuilder.CreateIndex(
                name: "IX_ItensDevolucoesVendas_EmpresaId_ItemVendaId",
                table: "ItensDevolucoesVendas",
                columns: new[] { "EmpresaId", "ItemVendaId" });

            migrationBuilder.CreateIndex(
                name: "IX_PagamentosDevolucoesVendas_EmpresaId_FilialId_DevolucaoVendaId",
                table: "PagamentosDevolucoesVendas",
                columns: new[] { "EmpresaId", "FilialId", "DevolucaoVendaId" });

            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM [Empresas])
                BEGIN
                    IF NOT EXISTS (SELECT 1 FROM [Permissoes] WHERE [Codigo] = N'venda.devolver')
                        INSERT INTO [Permissoes] ([Id], [Codigo], [Descricao], [CriadoEmUtc])
                        VALUES (NEWID(), N'venda.devolver', N'Registrar devoluções de vendas', SYSUTCDATETIME());
                    INSERT INTO [PerfisPermissoes] ([Id], [EmpresaId], [PerfilId], [PermissaoId], [CriadoEmUtc])
                    SELECT NEWID(), perfil.[EmpresaId], perfil.[Id], permissao.[Id], SYSUTCDATETIME()
                    FROM [Perfis] AS perfil CROSS JOIN [Permissoes] AS permissao
                    WHERE perfil.[Tipo] = 2 AND permissao.[Codigo] = N'venda.devolver'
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
                WHERE permissao.[Codigo] = N'venda.devolver';
                DELETE perfilPermissao FROM [PerfisPermissoes] AS perfilPermissao
                INNER JOIN [Permissoes] AS permissao ON permissao.[Id] = perfilPermissao.[PermissaoId]
                WHERE permissao.[Codigo] = N'venda.devolver';
                DELETE FROM [Permissoes] WHERE [Codigo] = N'venda.devolver';
                """);
            migrationBuilder.DropTable(
                name: "ItensDevolucoesVendas");

            migrationBuilder.DropTable(
                name: "PagamentosDevolucoesVendas");

            migrationBuilder.DropTable(
                name: "DevolucoesVendas");
        }
    }
}
