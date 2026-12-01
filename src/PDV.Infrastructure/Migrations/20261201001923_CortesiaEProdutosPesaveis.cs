using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PDV.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CortesiaEProdutosPesaveis : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Cortesia",
                table: "Produtos",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "Pesavel",
                table: "Produtos",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "PrecisaoQuantidade",
                table: "Produtos",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "Cortesia",
                table: "ItensVenda",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "Pesavel",
                table: "ItensVenda",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "PrecisaoQuantidade",
                table: "ItensVenda",
                type: "int",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Cortesia",
                table: "Produtos");

            migrationBuilder.DropColumn(
                name: "Pesavel",
                table: "Produtos");

            migrationBuilder.DropColumn(
                name: "PrecisaoQuantidade",
                table: "Produtos");

            migrationBuilder.DropColumn(
                name: "Cortesia",
                table: "ItensVenda");

            migrationBuilder.DropColumn(
                name: "Pesavel",
                table: "ItensVenda");

            migrationBuilder.DropColumn(
                name: "PrecisaoQuantidade",
                table: "ItensVenda");
        }
    }
}
