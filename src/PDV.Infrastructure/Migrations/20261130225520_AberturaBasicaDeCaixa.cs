using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PDV.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AberturaBasicaDeCaixa : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Caixas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FilialId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Codigo = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Nome = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Ativo = table.Column<bool>(type: "bit", nullable: false),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Caixas", x => x.Id);
                    table.UniqueConstraint("AK_Caixas_EmpresaId_FilialId_Id", x => new { x.EmpresaId, x.FilialId, x.Id });
                    table.ForeignKey(
                        name: "FK_Caixas_Filiais_FilialId",
                        column: x => x.FilialId,
                        principalTable: "Filiais",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "OperacoesCaixa",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FilialId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaixaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UsuarioAberturaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AbertoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EncerradoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UsuarioEncerramentoId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OperacoesCaixa", x => x.Id);
                    table.UniqueConstraint("AK_OperacoesCaixa_EmpresaId_FilialId_Id", x => new { x.EmpresaId, x.FilialId, x.Id });
                    table.ForeignKey(
                        name: "FK_OperacoesCaixa_Caixas_EmpresaId_FilialId_CaixaId",
                        columns: x => new { x.EmpresaId, x.FilialId, x.CaixaId },
                        principalTable: "Caixas",
                        principalColumns: new[] { "EmpresaId", "FilialId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OperacoesCaixa_Usuarios_EmpresaId_UsuarioAberturaId",
                        columns: x => new { x.EmpresaId, x.UsuarioAberturaId },
                        principalTable: "Usuarios",
                        principalColumns: new[] { "EmpresaId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OperacoesCaixa_Usuarios_EmpresaId_UsuarioEncerramentoId",
                        columns: x => new { x.EmpresaId, x.UsuarioEncerramentoId },
                        principalTable: "Usuarios",
                        principalColumns: new[] { "EmpresaId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Caixas_EmpresaId_FilialId_Codigo",
                table: "Caixas",
                columns: new[] { "EmpresaId", "FilialId", "Codigo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Caixas_FilialId",
                table: "Caixas",
                column: "FilialId");

            migrationBuilder.CreateIndex(
                name: "IX_OperacoesCaixa_EmpresaId_FilialId_AbertoEmUtc",
                table: "OperacoesCaixa",
                columns: new[] { "EmpresaId", "FilialId", "AbertoEmUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_OperacoesCaixa_EmpresaId_FilialId_CaixaId",
                table: "OperacoesCaixa",
                columns: new[] { "EmpresaId", "FilialId", "CaixaId" },
                unique: true,
                filter: "[EncerradoEmUtc] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_OperacoesCaixa_EmpresaId_UsuarioAberturaId",
                table: "OperacoesCaixa",
                columns: new[] { "EmpresaId", "UsuarioAberturaId" });

            migrationBuilder.CreateIndex(
                name: "IX_OperacoesCaixa_EmpresaId_UsuarioEncerramentoId",
                table: "OperacoesCaixa",
                columns: new[] { "EmpresaId", "UsuarioEncerramentoId" });

            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM [Perfis])
                BEGIN
                    DECLARE @PermissoesCaixa TABLE (
                        [Id] uniqueidentifier NOT NULL,
                        [Codigo] nvarchar(100) NOT NULL,
                        [Descricao] nvarchar(300) NOT NULL);

                    INSERT INTO @PermissoesCaixa ([Id], [Codigo], [Descricao]) VALUES
                        ('c0000000-0000-7000-8000-000000000001', N'caixa.consultar', N'Consultar caixas e operações'),
                        ('c0000000-0000-7000-8000-000000000002', N'caixa.configurar', N'Configurar caixas por filial'),
                        ('c0000000-0000-7000-8000-000000000003', N'caixa.abrir', N'Abrir caixas');

                    INSERT INTO [Permissoes] ([Id], [Codigo], [Descricao], [CriadoEmUtc])
                    SELECT nova.[Id], nova.[Codigo], nova.[Descricao], SYSUTCDATETIME()
                    FROM @PermissoesCaixa AS nova
                    WHERE NOT EXISTS (
                        SELECT 1 FROM [Permissoes] AS existente WHERE existente.[Codigo] = nova.[Codigo]);

                    INSERT INTO [PerfisPermissoes] ([Id], [EmpresaId], [PerfilId], [PermissaoId], [CriadoEmUtc])
                    SELECT NEWID(), perfil.[EmpresaId], perfil.[Id], permissao.[Id], SYSUTCDATETIME()
                    FROM [Perfis] AS perfil
                    CROSS JOIN @PermissoesCaixa AS permissao
                    WHERE (
                        perfil.[Tipo] IN (1, 2) OR
                        (perfil.[Tipo] = 3 AND permissao.[Codigo] IN (N'caixa.consultar', N'caixa.abrir')))
                      AND EXISTS (
                        SELECT 1 FROM [Permissoes] AS existente
                        WHERE existente.[Id] = permissao.[Id] AND existente.[Codigo] = permissao.[Codigo])
                      AND NOT EXISTS (
                        SELECT 1 FROM [PerfisPermissoes] AS existente
                        WHERE existente.[PerfilId] = perfil.[Id]
                          AND existente.[PermissaoId] = permissao.[Id]);
                END
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OperacoesCaixa");

            migrationBuilder.DropTable(
                name: "Caixas");
        }
    }
}
