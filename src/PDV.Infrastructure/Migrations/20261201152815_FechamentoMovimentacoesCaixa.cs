using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PDV.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class FechamentoMovimentacoesCaixa : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "CreditoDeclarado",
                table: "OperacoesCaixa",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CreditoEsperado",
                table: "OperacoesCaixa",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DebitoDeclarado",
                table: "OperacoesCaixa",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DebitoEsperado",
                table: "OperacoesCaixa",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DinheiroDeclarado",
                table: "OperacoesCaixa",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DinheiroEsperado",
                table: "OperacoesCaixa",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "JustificativaFechamento",
                table: "OperacoesCaixa",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PixDeclarado",
                table: "OperacoesCaixa",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PixEsperado",
                table: "OperacoesCaixa",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ValorInicial",
                table: "OperacoesCaixa",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "MovimentacoesCaixa",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FilialId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OperacaoCaixaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Tipo = table.Column<int>(type: "int", nullable: false),
                    Valor = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Justificativa = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    OcorridaEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MovimentacoesCaixa", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MovimentacoesCaixa_OperacoesCaixa_EmpresaId_FilialId_OperacaoCaixaId",
                        columns: x => new { x.EmpresaId, x.FilialId, x.OperacaoCaixaId },
                        principalTable: "OperacoesCaixa",
                        principalColumns: new[] { "EmpresaId", "FilialId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MovimentacoesCaixa_Usuarios_EmpresaId_UsuarioId",
                        columns: x => new { x.EmpresaId, x.UsuarioId },
                        principalTable: "Usuarios",
                        principalColumns: new[] { "EmpresaId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MovimentacoesCaixa_EmpresaId_FilialId_OperacaoCaixaId_OcorridaEmUtc",
                table: "MovimentacoesCaixa",
                columns: new[] { "EmpresaId", "FilialId", "OperacaoCaixaId", "OcorridaEmUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_MovimentacoesCaixa_EmpresaId_UsuarioId",
                table: "MovimentacoesCaixa",
                columns: new[] { "EmpresaId", "UsuarioId" });

            migrationBuilder.Sql("""
                INSERT INTO [Permissoes] ([Id], [Codigo], [Descricao], [CriadoEmUtc])
                SELECT NEWID(), v.[Codigo], v.[Descricao], SYSUTCDATETIME()
                FROM (VALUES
                    (N'caixa.fechar', N'Fechar caixas e conferir valores'),
                    (N'caixa.movimentar', N'Registrar suprimentos e sangrias')
                ) AS v([Codigo], [Descricao])
                WHERE NOT EXISTS (SELECT 1 FROM [Permissoes] p WHERE p.[Codigo] = v.[Codigo]);

                INSERT INTO [PerfisPermissoes] ([Id], [EmpresaId], [PerfilId], [PermissaoId], [CriadoEmUtc])
                SELECT NEWID(), perfil.[EmpresaId], perfil.[Id], permissao.[Id], SYSUTCDATETIME()
                FROM [Perfis] perfil
                JOIN [Permissoes] permissao ON permissao.[Codigo] IN (N'caixa.fechar', N'caixa.movimentar')
                WHERE perfil.[Tipo] IN (1, 2, 3)
                  AND NOT EXISTS (
                    SELECT 1 FROM [PerfisPermissoes] existente
                    WHERE existente.[PerfilId] = perfil.[Id] AND existente.[PermissaoId] = permissao.[Id]
                  );
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MovimentacoesCaixa");

            migrationBuilder.DropColumn(
                name: "CreditoDeclarado",
                table: "OperacoesCaixa");

            migrationBuilder.DropColumn(
                name: "CreditoEsperado",
                table: "OperacoesCaixa");

            migrationBuilder.DropColumn(
                name: "DebitoDeclarado",
                table: "OperacoesCaixa");

            migrationBuilder.DropColumn(
                name: "DebitoEsperado",
                table: "OperacoesCaixa");

            migrationBuilder.DropColumn(
                name: "DinheiroDeclarado",
                table: "OperacoesCaixa");

            migrationBuilder.DropColumn(
                name: "DinheiroEsperado",
                table: "OperacoesCaixa");

            migrationBuilder.DropColumn(
                name: "JustificativaFechamento",
                table: "OperacoesCaixa");

            migrationBuilder.DropColumn(
                name: "PixDeclarado",
                table: "OperacoesCaixa");

            migrationBuilder.DropColumn(
                name: "PixEsperado",
                table: "OperacoesCaixa");

            migrationBuilder.DropColumn(
                name: "ValorInicial",
                table: "OperacoesCaixa");
        }
    }
}
