using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PDV.Domain;

namespace PDV.Infrastructure;

internal class EmpresaConfig : IEntityTypeConfiguration<Empresa>
{
    public void Configure(EntityTypeBuilder<Empresa> b)
    {
        b.Property(x => x.Codigo).HasMaxLength(30).IsRequired();
        b.Property(x => x.RazaoSocial).HasMaxLength(200).IsRequired();
        b.Property(x => x.NomeFantasia).HasMaxLength(200);
        b.Property(x => x.Cnpj).HasMaxLength(14).IsRequired();
        b.Property(x => x.PermiteEstoqueNegativo).HasDefaultValue(false);
        b.HasIndex(x => x.Codigo).IsUnique();
        b.HasIndex(x => x.Cnpj).IsUnique();
    }
}

internal class FilialConfig : IEntityTypeConfiguration<Filial>
{
    public void Configure(EntityTypeBuilder<Filial> b)
    {
        b.Property(x => x.Codigo).HasMaxLength(30).IsRequired();
        b.Property(x => x.Nome).HasMaxLength(200).IsRequired();
        b.Property(x => x.PermiteEstoqueNegativo);
        b.HasIndex(x => new { x.EmpresaId, x.Codigo }).IsUnique();
        b.HasOne(x => x.Empresa).WithMany(e => e.Filiais).HasForeignKey(x => x.EmpresaId);
    }
}

internal class DepartamentoConfig : IEntityTypeConfiguration<Departamento>
{
    public void Configure(EntityTypeBuilder<Departamento> b)
    {
        b.Property(x => x.Nome).HasMaxLength(100).IsRequired();
        b.Property(x => x.Segmento).HasMaxLength(100);
        b.HasAlternateKey(x => new { x.EmpresaId, x.Id });
        b.HasIndex(x => new { x.EmpresaId, x.Nome }).IsUnique();
    }
}

internal class CategoriaConfig : IEntityTypeConfiguration<Categoria>
{
    public void Configure(EntityTypeBuilder<Categoria> b)
    {
        b.Property(x => x.Nome).HasMaxLength(100).IsRequired();
        b.HasAlternateKey(x => new { x.EmpresaId, x.Id });
        b.HasIndex(x => new { x.EmpresaId, x.DepartamentoId, x.Nome }).IsUnique();
        b.HasOne(x => x.Departamento)
            .WithMany(x => x.Categorias)
            .HasForeignKey(x => new { x.EmpresaId, x.DepartamentoId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.Id });
    }
}

internal class SubcategoriaConfig : IEntityTypeConfiguration<Subcategoria>
{
    public void Configure(EntityTypeBuilder<Subcategoria> b)
    {
        b.Property(x => x.Nome).HasMaxLength(100).IsRequired();
        b.HasAlternateKey(x => new { x.EmpresaId, x.Id });
        b.HasIndex(x => new { x.EmpresaId, x.CategoriaId, x.Nome }).IsUnique();
        b.HasOne(x => x.Categoria)
            .WithMany(x => x.Subcategorias)
            .HasForeignKey(x => new { x.EmpresaId, x.CategoriaId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.Id });
    }
}

internal class ProdutoConfig : IEntityTypeConfiguration<Produto>
{
    public void Configure(EntityTypeBuilder<Produto> b)
    {
        b.Property(x => x.Descricao).HasMaxLength(200).IsRequired();
        b.Property(x => x.UnidadeMedida).HasMaxLength(30).IsRequired();
        b.Property(x => x.Pesavel).IsRequired();
        b.Property(x => x.PrecisaoQuantidade).IsRequired();
        b.Property(x => x.Cortesia).IsRequired();
        b.Property(x => x.Status).IsRequired();
        b.Property(x => x.UsoInterno).IsRequired();
        b.HasAlternateKey(x => new { x.EmpresaId, x.Id });
        b.HasIndex(x => new { x.EmpresaId, x.Descricao });
        b.HasOne(x => x.Subcategoria)
            .WithMany(x => x.Produtos)
            .HasForeignKey(x => new { x.EmpresaId, x.SubcategoriaId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.Id });
    }
}

internal class CodigoBarrasProdutoConfig : IEntityTypeConfiguration<CodigoBarrasProduto>
{
    public void Configure(EntityTypeBuilder<CodigoBarrasProduto> b)
    {
        b.Property(x => x.Codigo).HasMaxLength(100).IsRequired();
        b.Property(x => x.Ativo).HasDefaultValue(true);
        b.HasIndex(x => new { x.EmpresaId, x.Codigo }).IsUnique();
        b.HasOne(x => x.Produto)
            .WithMany(x => x.CodigosBarras)
            .HasForeignKey(x => new { x.EmpresaId, x.ProdutoId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.Id });
    }
}

internal class PerfilConfig : IEntityTypeConfiguration<Perfil>
{
    public void Configure(EntityTypeBuilder<Perfil> b)
    {
        b.Property(x => x.Nome).HasMaxLength(100).IsRequired();
        b.HasIndex(x => new { x.EmpresaId, x.Nome }).IsUnique();
    }
}

internal class PermissaoConfig : IEntityTypeConfiguration<Permissao>
{
    public void Configure(EntityTypeBuilder<Permissao> b)
    {
        b.Property(x => x.Codigo).HasMaxLength(100).IsRequired();
        b.Property(x => x.Descricao).HasMaxLength(300).IsRequired();
        b.HasIndex(x => x.Codigo).IsUnique();
    }
}

internal class PerfilPermissaoConfig : IEntityTypeConfiguration<PerfilPermissao>
{
    public void Configure(EntityTypeBuilder<PerfilPermissao> b)
    {
        b.HasIndex(x => new { x.PerfilId, x.PermissaoId }).IsUnique();
        b.HasOne(x => x.Perfil).WithMany(p => p.Permissoes).HasForeignKey(x => x.PerfilId);
        b.HasOne(x => x.Permissao).WithMany().HasForeignKey(x => x.PermissaoId);
    }
}

internal class UsuarioConfig : IEntityTypeConfiguration<Usuario>
{
    public void Configure(EntityTypeBuilder<Usuario> b)
    {
        b.Property(x => x.Nome).HasMaxLength(200).IsRequired();
        b.Property(x => x.Login).HasMaxLength(100).IsRequired();
        b.Property(x => x.Email).HasMaxLength(200);
        b.Property(x => x.SenhaHash).HasMaxLength(500).IsRequired();
        b.Property(x => x.PinHash).HasMaxLength(500);
        b.HasAlternateKey(x => new { x.EmpresaId, x.Id });
        b.HasIndex(x => new { x.EmpresaId, x.Login }).IsUnique();
        b.HasOne(x => x.Perfil).WithMany().HasForeignKey(x => x.PerfilId);
    }
}

internal class UsuarioPermissaoConfig : IEntityTypeConfiguration<UsuarioPermissao>
{
    public void Configure(EntityTypeBuilder<UsuarioPermissao> b)
        => b.HasIndex(x => new { x.UsuarioId, x.PermissaoId }).IsUnique();
}

internal class UsuarioFilialConfig : IEntityTypeConfiguration<UsuarioFilial>
{
    public void Configure(EntityTypeBuilder<UsuarioFilial> b)
        => b.HasIndex(x => new { x.UsuarioId, x.FilialId }).IsUnique();
}

internal class SessaoConfig : IEntityTypeConfiguration<Sessao>
{
    public void Configure(EntityTypeBuilder<Sessao> b)
    {
        b.Property(x => x.TokenHash).HasMaxLength(200).IsRequired();
        b.Property(x => x.Dispositivo).HasMaxLength(200);
        b.HasIndex(x => x.TokenHash).IsUnique();
    }
}

internal class LogAutenticacaoConfig : IEntityTypeConfiguration<LogAutenticacao>
{
    public void Configure(EntityTypeBuilder<LogAutenticacao> b)
    {
        b.Property(x => x.Login).HasMaxLength(100).IsRequired();
        b.Property(x => x.MotivoFalha).HasMaxLength(200);
        b.Property(x => x.Ip).HasMaxLength(64);
        b.HasIndex(x => new { x.EmpresaId, x.OcorridoEmUtc });
    }
}

internal class AutorizacaoConfig : IEntityTypeConfiguration<AutorizacaoOperacao>
{
    public void Configure(EntityTypeBuilder<AutorizacaoOperacao> b)
    {
        b.Property(x => x.Operacao).HasMaxLength(100).IsRequired();
        b.Property(x => x.Referencia).HasMaxLength(100);
        b.Property(x => x.Justificativa).HasMaxLength(500);
        b.HasAlternateKey(x => new { x.EmpresaId, x.Id });
        b.HasIndex(x => new { x.EmpresaId, x.SolicitadaEmUtc });
    }
}

internal class SaldoEstoqueConfig : IEntityTypeConfiguration<SaldoEstoque>
{
    public void Configure(EntityTypeBuilder<SaldoEstoque> b)
    {
        b.Property(x => x.Quantidade).HasPrecision(18, 6);
        b.Property(x => x.EstoqueMinimo).HasPrecision(18, 6);
        b.Property(x => x.EstoqueIdeal).HasPrecision(18, 6);
        b.HasAlternateKey(x => new { x.EmpresaId, x.Id });
        b.HasIndex(x => new { x.EmpresaId, x.FilialId, x.ProdutoId }).IsUnique();
        b.HasOne(x => x.Filial).WithMany()
            .HasForeignKey(x => x.FilialId);
        b.HasOne(x => x.Produto).WithMany()
            .HasForeignKey(x => new { x.EmpresaId, x.ProdutoId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.Id });
    }
}

internal class CondicaoComercialProdutoConfig : IEntityTypeConfiguration<CondicaoComercialProduto>
{
    public void Configure(EntityTypeBuilder<CondicaoComercialProduto> b)
    {
        b.Property(x => x.CustoMedio).HasPrecision(18, 2);
        b.Property(x => x.UltimoCustoAquisicao).HasPrecision(18, 2);
        b.Property(x => x.MarkupPercentual).HasPrecision(18, 4);
        b.Property(x => x.PrecoVenda).HasPrecision(18, 2);
        b.HasAlternateKey(x => new { x.EmpresaId, x.FilialId, x.Id });
        b.HasIndex(x => new { x.EmpresaId, x.FilialId, x.ProdutoId }).IsUnique();
        b.HasOne(x => x.Filial).WithMany()
            .HasForeignKey(x => x.FilialId);
        b.HasOne(x => x.Produto).WithMany()
            .HasForeignKey(x => new { x.EmpresaId, x.ProdutoId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.Id });
    }
}

internal class CaixaConfig : IEntityTypeConfiguration<Caixa>
{
    public void Configure(EntityTypeBuilder<Caixa> b)
    {
        b.Property(x => x.Codigo).HasMaxLength(30).IsRequired();
        b.Property(x => x.Nome).HasMaxLength(100).IsRequired();
        b.Property(x => x.Ativo).IsRequired();
        b.HasAlternateKey(x => new { x.EmpresaId, x.FilialId, x.Id });
        b.HasIndex(x => new { x.EmpresaId, x.FilialId, x.Codigo }).IsUnique();
        b.HasOne<Filial>().WithMany().HasForeignKey(x => x.FilialId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal class ConfiguracaoPagamentoFilialConfig : IEntityTypeConfiguration<ConfiguracaoPagamentoFilial>
{
    public void Configure(EntityTypeBuilder<ConfiguracaoPagamentoFilial> b)
    {
        b.HasAlternateKey(x => new { x.EmpresaId, x.FilialId, x.Id });
        b.HasIndex(x => new { x.EmpresaId, x.FilialId }).IsUnique();
        b.HasOne<Filial>().WithMany().HasForeignKey(x => x.FilialId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal class OperacaoCaixaConfig : IEntityTypeConfiguration<OperacaoCaixa>
{
    public void Configure(EntityTypeBuilder<OperacaoCaixa> b)
    {
        b.Property(x => x.ValorInicial).HasPrecision(18, 2);
        b.Property(x => x.DinheiroEsperado).HasPrecision(18, 2);
        b.Property(x => x.PixEsperado).HasPrecision(18, 2);
        b.Property(x => x.CreditoEsperado).HasPrecision(18, 2);
        b.Property(x => x.DebitoEsperado).HasPrecision(18, 2);
        b.Property(x => x.DinheiroDeclarado).HasPrecision(18, 2);
        b.Property(x => x.PixDeclarado).HasPrecision(18, 2);
        b.Property(x => x.CreditoDeclarado).HasPrecision(18, 2);
        b.Property(x => x.DebitoDeclarado).HasPrecision(18, 2);
        b.Property(x => x.JustificativaFechamento).HasMaxLength(500);
        b.HasAlternateKey(x => new { x.EmpresaId, x.FilialId, x.Id });
        b.HasIndex(x => new { x.EmpresaId, x.FilialId, x.CaixaId })
            .IsUnique()
            .HasFilter("[EncerradoEmUtc] IS NULL");
        b.HasIndex(x => new { x.EmpresaId, x.FilialId, x.AbertoEmUtc });
        b.HasOne<Caixa>().WithMany()
            .HasForeignKey(x => new { x.EmpresaId, x.FilialId, x.CaixaId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.FilialId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Usuario>().WithMany()
            .HasForeignKey(x => new { x.EmpresaId, x.UsuarioAberturaId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Usuario>().WithMany()
            .HasForeignKey(x => new { x.EmpresaId, x.UsuarioEncerramentoId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal class MovimentacaoCaixaConfig : IEntityTypeConfiguration<MovimentacaoCaixa>
{
    public void Configure(EntityTypeBuilder<MovimentacaoCaixa> b)
    {
        b.Property(x => x.Tipo).IsRequired();
        b.Property(x => x.Valor).HasPrecision(18, 2);
        b.Property(x => x.Justificativa).HasMaxLength(500).IsRequired();
        b.HasIndex(x => new { x.EmpresaId, x.FilialId, x.OperacaoCaixaId, x.OcorridaEmUtc });
        b.HasOne<OperacaoCaixa>().WithMany()
            .HasForeignKey(x => new { x.EmpresaId, x.FilialId, x.OperacaoCaixaId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.FilialId, x.Id });
        b.HasOne<Usuario>().WithMany()
            .HasForeignKey(x => new { x.EmpresaId, x.UsuarioId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.Id });
    }
}

internal class VendaConfig : IEntityTypeConfiguration<Venda>
{
    public void Configure(EntityTypeBuilder<Venda> b)
    {
        b.Property(x => x.Status).IsRequired();
        b.Property(x => x.EstornoFinanceiroConfirmado).IsRequired();
        b.Property(x => x.JustificativaCancelamento).HasMaxLength(500);
        b.HasAlternateKey(x => new { x.EmpresaId, x.FilialId, x.Id });
        b.HasIndex(x => new { x.EmpresaId, x.FilialId, x.OperacaoCaixaId })
            .IsUnique().HasFilter("[Status] = 1");
        b.HasIndex(x => new { x.EmpresaId, x.OperacaoCaixaId, x.Status });
        b.HasIndex(x => new { x.EmpresaId, x.FilialId, x.FinalizadaEmUtc });
        b.HasOne<OperacaoCaixa>().WithMany()
            .HasForeignKey(x => new { x.EmpresaId, x.FilialId, x.OperacaoCaixaId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.FilialId, x.Id });
        b.HasOne<Usuario>().WithMany()
            .HasForeignKey(x => new { x.EmpresaId, x.OperadorId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.Id });
        b.HasOne<Usuario>().WithMany()
            .HasForeignKey(x => new { x.EmpresaId, x.CanceladaPorId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.Id });
        b.HasOne<Cliente>().WithMany()
            .HasForeignKey(x => new { x.EmpresaId, x.ClienteId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.Id });
    }
}

internal class ClienteConfig : IEntityTypeConfiguration<Cliente>
{
    public void Configure(EntityTypeBuilder<Cliente> b)
    {
        b.Property(x => x.Nome).HasMaxLength(160).IsRequired();
        b.Property(x => x.Documento).HasMaxLength(14);
        b.Property(x => x.Telefone).HasMaxLength(20);
        b.Property(x => x.Email).HasMaxLength(254);
        b.Property(x => x.SaldoCredito).HasPrecision(18, 2);
        b.Property(x => x.Ativo).IsRequired();
        b.HasAlternateKey(x => new { x.EmpresaId, x.Id });
        b.HasIndex(x => new { x.EmpresaId, x.Documento }).IsUnique()
            .HasFilter("[Documento] IS NOT NULL");
        b.HasIndex(x => new { x.EmpresaId, x.Nome });
    }
}

internal class MovimentoCreditoClienteConfig : IEntityTypeConfiguration<MovimentoCreditoCliente>
{
    public void Configure(EntityTypeBuilder<MovimentoCreditoCliente> b)
    {
        b.Property(x => x.Tipo).IsRequired();
        b.Property(x => x.Valor).HasPrecision(18, 2);
        b.Property(x => x.SaldoAnterior).HasPrecision(18, 2);
        b.Property(x => x.SaldoResultante).HasPrecision(18, 2);
        b.Property(x => x.Justificativa).HasMaxLength(500);
        b.HasIndex(x => new { x.EmpresaId, x.ClienteId, x.OcorridoEmUtc });
        b.HasOne<Cliente>().WithMany()
            .HasForeignKey(x => new { x.EmpresaId, x.ClienteId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.Id });
    }
}

internal class DevolucaoVendaConfig : IEntityTypeConfiguration<DevolucaoVenda>
{
    public void Configure(EntityTypeBuilder<DevolucaoVenda> b)
    {
        b.Property(x => x.Motivo).HasMaxLength(500).IsRequired();
        b.Property(x => x.EstornoFinanceiroConfirmado).IsRequired();
        b.Property(x => x.ForaDoPrazo).IsRequired();
        b.Property(x => x.JustificativaForaDoPrazo).HasMaxLength(500);
        b.HasAlternateKey(x => new { x.EmpresaId, x.FilialId, x.Id });
        b.HasIndex(x => new { x.EmpresaId, x.VendaId, x.DevolvidaEmUtc });
        b.HasOne<Venda>().WithMany().HasForeignKey(x => new { x.EmpresaId, x.FilialId, x.VendaId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.FilialId, x.Id });
        b.HasOne<MotivoDevolucao>().WithMany().HasForeignKey(x => new { x.EmpresaId, x.MotivoDevolucaoId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.Id });
        b.HasOne<OperacaoCaixa>().WithMany().HasForeignKey(x => new { x.EmpresaId, x.FilialId, x.OperacaoCaixaId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.FilialId, x.Id });
    }
}

internal class MotivoDevolucaoConfig : IEntityTypeConfiguration<MotivoDevolucao>
{
    public void Configure(EntityTypeBuilder<MotivoDevolucao> b)
    {
        b.Property(x => x.Nome).HasMaxLength(100).IsRequired();
        b.Property(x => x.Padrao).IsRequired();
        b.Property(x => x.Ativo).IsRequired();
        b.HasAlternateKey(x => new { x.EmpresaId, x.Id });
        b.HasIndex(x => new { x.EmpresaId, x.Nome }).IsUnique();
    }
}

internal class PoliticaDevolucaoConfig : IEntityTypeConfiguration<PoliticaDevolucao>
{
    public void Configure(EntityTypeBuilder<PoliticaDevolucao> b)
    {
        b.Property(x => x.PrazoDias).IsRequired();
        b.Property(x => x.PermiteForaDoPrazo).IsRequired();
        b.Property(x => x.PermiteAposFechamento).IsRequired();
        b.Property(x => x.ValidadeValeTrocaDias).HasDefaultValue(180).IsRequired();
        b.Property(x => x.PermiteUsoParcialValeTroca).HasDefaultValue(true).IsRequired();
        b.Property(x => x.LimiteValesTrocaPorVenda).HasDefaultValue(1).IsRequired();
        b.HasIndex(x => x.EmpresaId).IsUnique();
        b.ToTable(t =>
        {
            t.HasCheckConstraint("CK_PoliticasDevolucao_PrazoDias", "[PrazoDias] BETWEEN 1 AND 365");
            t.HasCheckConstraint("CK_PoliticasDevolucao_ValidadeValeTrocaDias", "[ValidadeValeTrocaDias] BETWEEN 1 AND 3650");
            t.HasCheckConstraint("CK_PoliticasDevolucao_LimiteValesTrocaPorVenda", "[LimiteValesTrocaPorVenda] BETWEEN 1 AND 4");
        });
    }
}

internal class ItemDevolucaoVendaConfig : IEntityTypeConfiguration<ItemDevolucaoVenda>
{
    public void Configure(EntityTypeBuilder<ItemDevolucaoVenda> b)
    {
        b.Property(x => x.DescricaoProduto).HasMaxLength(200).IsRequired();
        b.Property(x => x.Quantidade).HasPrecision(18, 6);
        b.Property(x => x.PrecoUnitario).HasPrecision(18, 2);
        b.Property(x => x.Subtotal).HasPrecision(18, 2);
        b.Property(x => x.Destino).IsRequired();
        b.HasIndex(x => new { x.EmpresaId, x.ItemVendaId });
        b.HasOne<DevolucaoVenda>().WithMany().HasForeignKey(x => new { x.EmpresaId, x.FilialId, x.DevolucaoVendaId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.FilialId, x.Id });
        b.HasOne<ItemVenda>().WithMany().HasForeignKey(x => new { x.EmpresaId, x.FilialId, x.ItemVendaId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.FilialId, x.Id });
    }
}

internal class PagamentoDevolucaoVendaConfig : IEntityTypeConfiguration<PagamentoDevolucaoVenda>
{
    public void Configure(EntityTypeBuilder<PagamentoDevolucaoVenda> b)
    {
        b.Property(x => x.Forma).IsRequired();
        b.Property(x => x.Valor).HasPrecision(18, 2);
        b.Property(x => x.EstornoExternoConfirmado).IsRequired();
        b.HasOne<DevolucaoVenda>().WithMany().HasForeignKey(x => new { x.EmpresaId, x.FilialId, x.DevolucaoVendaId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.FilialId, x.Id });
        b.HasOne<ValeTroca>().WithMany()
            .HasForeignKey(x => new { x.EmpresaId, x.ValeTrocaId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.Id });
    }
}

internal class ItemVendaConfig : IEntityTypeConfiguration<ItemVenda>
{
    public void Configure(EntityTypeBuilder<ItemVenda> b)
    {
        b.Property(x => x.DescricaoProduto).HasMaxLength(200).IsRequired();
        b.Property(x => x.UnidadeMedida).HasMaxLength(30).IsRequired();
        b.Property(x => x.Pesavel).IsRequired();
        b.Property(x => x.PrecisaoQuantidade).IsRequired();
        b.Property(x => x.Cortesia).IsRequired();
        b.Property(x => x.Quantidade).HasPrecision(18, 6);
        b.Property(x => x.PrecoUnitario).HasPrecision(18, 2);
        b.Property(x => x.Subtotal).HasPrecision(18, 2);
        b.Property(x => x.Removido).IsRequired();
        b.Property(x => x.JustificativaRemocao).HasMaxLength(500);
        b.HasAlternateKey(x => new { x.EmpresaId, x.FilialId, x.Id });
        b.HasIndex(x => new { x.EmpresaId, x.FilialId, x.VendaId });
        b.HasOne<Venda>().WithMany(x => x.Itens)
            .HasForeignKey(x => new { x.EmpresaId, x.FilialId, x.VendaId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.FilialId, x.Id });
        b.HasOne<Produto>().WithMany()
            .HasForeignKey(x => new { x.EmpresaId, x.ProdutoId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.Id });
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => new { x.EmpresaId, x.RemovidoPorId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => new { x.EmpresaId, x.AutorizadorId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AutorizacaoOperacao>().WithMany()
            .HasForeignKey(x => new { x.EmpresaId, x.AutorizacaoOperacaoId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal class PagamentoVendaConfig : IEntityTypeConfiguration<PagamentoVenda>
{
    public void Configure(EntityTypeBuilder<PagamentoVenda> b)
    {
        b.Property(x => x.Forma).IsRequired();
        b.Property(x => x.Estorno).IsRequired();
        b.Property(x => x.Valor).HasPrecision(18, 2);
        b.Property(x => x.ValorRecebido).HasPrecision(18, 2);
        b.HasIndex(x => new { x.EmpresaId, x.FilialId, x.VendaId });
        b.HasOne<Venda>().WithMany()
            .HasForeignKey(x => new { x.EmpresaId, x.FilialId, x.VendaId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.FilialId, x.Id });
        b.HasOne<ValeTroca>().WithMany()
            .HasForeignKey(x => new { x.EmpresaId, x.ValeTrocaId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.Id });
    }
}

internal class ValeTrocaConfig : IEntityTypeConfiguration<ValeTroca>
{
    public void Configure(EntityTypeBuilder<ValeTroca> b)
    {
        b.Property(x => x.Codigo).HasMaxLength(16).IsUnicode(false).IsRequired();
        b.Property(x => x.Saldo).HasPrecision(18, 2);
        b.Property(x => x.Situacao).IsRequired();
        b.HasAlternateKey(x => new { x.EmpresaId, x.Id });
        b.HasIndex(x => x.Codigo).IsUnique();
        b.HasIndex(x => new { x.EmpresaId, x.DevolucaoVendaId });
        b.HasIndex(x => new { x.EmpresaId, x.ClienteId, x.ValidoAteUtc });
        b.ToTable(t => t.HasCheckConstraint("CK_ValesTroca_Saldo", "[Saldo] >= 0"));
        b.HasOne<Filial>().WithMany()
            .HasForeignKey(x => x.FilialEmissaoId);
        b.HasOne<Cliente>().WithMany()
            .HasForeignKey(x => new { x.EmpresaId, x.ClienteId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.Id });
        b.HasOne<ValeTroca>().WithMany()
            .HasForeignKey(x => new { x.EmpresaId, x.ValeOrigemId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.Id });
        b.HasOne<DevolucaoVenda>().WithMany()
            .HasForeignKey(x => new { x.EmpresaId, x.FilialEmissaoId, x.DevolucaoVendaId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.FilialId, x.Id });
    }
}

internal class MovimentoValeTrocaConfig : IEntityTypeConfiguration<MovimentoValeTroca>
{
    public void Configure(EntityTypeBuilder<MovimentoValeTroca> b)
    {
        b.Property(x => x.Tipo).IsRequired();
        b.Property(x => x.Valor).HasPrecision(18, 2);
        b.Property(x => x.SaldoAnterior).HasPrecision(18, 2);
        b.Property(x => x.SaldoResultante).HasPrecision(18, 2);
        b.HasIndex(x => new { x.EmpresaId, x.ValeTrocaId, x.OcorridoEmUtc });
        b.HasIndex(x => new { x.EmpresaId, x.ValeTrocaId, x.OperacaoId, x.Tipo }).IsUnique();
        b.HasOne<ValeTroca>().WithMany()
            .HasForeignKey(x => new { x.EmpresaId, x.ValeTrocaId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.Id });
        b.HasOne<Usuario>().WithMany()
            .HasForeignKey(x => new { x.EmpresaId, x.UsuarioId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.Id });
    }
}

internal class MovimentoEstoqueConfig : IEntityTypeConfiguration<MovimentoEstoque>
{
    public void Configure(EntityTypeBuilder<MovimentoEstoque> b)
    {
        b.Property(x => x.Tipo).IsRequired();
        b.Property(x => x.Situacao).IsRequired();
        b.Property(x => x.Quantidade).HasPrecision(18, 6);
        b.Property(x => x.SaldoAnterior).HasPrecision(18, 6);
        b.Property(x => x.SaldoResultante).HasPrecision(18, 6);
        b.Property(x => x.Justificativa).HasMaxLength(500);
        b.HasAlternateKey(x => new { x.EmpresaId, x.Id });
        b.HasIndex(x => new { x.EmpresaId, x.FilialId, x.ProdutoId, x.SolicitadoEmUtc });
        b.HasIndex(x => x.AutorizacaoOperacaoId).IsUnique().HasFilter("[AutorizacaoOperacaoId] IS NOT NULL");
        b.HasOne(x => x.Filial).WithMany()
            .HasForeignKey(x => x.FilialId);
        b.HasOne(x => x.Produto).WithMany()
            .HasForeignKey(x => new { x.EmpresaId, x.ProdutoId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.Id });
        b.HasOne<Usuario>().WithMany()
            .HasForeignKey(x => new { x.EmpresaId, x.SolicitanteId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.Id });
        b.HasOne<Usuario>().WithMany()
            .HasForeignKey(x => new { x.EmpresaId, x.AutorizadorId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.Id });
        b.HasOne(x => x.InventarioEstoque).WithMany()
            .HasForeignKey(x => new { x.EmpresaId, x.FilialId, x.InventarioEstoqueId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.FilialId, x.Id });
        b.HasOne(x => x.AutorizacaoOperacao).WithMany()
            .HasForeignKey(x => new { x.EmpresaId, x.AutorizacaoOperacaoId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.Id });
    }
}

internal class InventarioEstoqueConfig : IEntityTypeConfiguration<InventarioEstoque>
{
    public void Configure(EntityTypeBuilder<InventarioEstoque> b)
    {
        b.Property(x => x.Tipo).IsRequired();
        b.Property(x => x.Justificativa).HasMaxLength(500);
        b.HasAlternateKey(x => new { x.EmpresaId, x.Id });
        b.HasAlternateKey(x => new { x.EmpresaId, x.FilialId, x.Id });
        b.HasIndex(x => new { x.EmpresaId, x.FilialId, x.ConcluidoEmUtc });
        b.HasOne(x => x.Filial).WithMany()
            .HasForeignKey(x => x.FilialId);
        b.HasOne<Usuario>().WithMany()
            .HasForeignKey(x => new { x.EmpresaId, x.UsuarioId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.Id });
    }
}

internal class ItemInventarioEstoqueConfig : IEntityTypeConfiguration<ItemInventarioEstoque>
{
    public void Configure(EntityTypeBuilder<ItemInventarioEstoque> b)
    {
        b.Property(x => x.SaldoAnterior).HasPrecision(18, 6);
        b.Property(x => x.QuantidadeContada).HasPrecision(18, 6);
        b.Property(x => x.Diferenca).HasPrecision(18, 6);
        b.HasIndex(x => new { x.EmpresaId, x.InventarioEstoqueId, x.ProdutoId }).IsUnique();
        b.HasOne(x => x.InventarioEstoque).WithMany(x => x.Itens)
            .HasForeignKey(x => new { x.EmpresaId, x.FilialId, x.InventarioEstoqueId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.FilialId, x.Id });
        b.HasOne(x => x.Produto).WithMany()
            .HasForeignKey(x => new { x.EmpresaId, x.ProdutoId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.Id });
    }
}

internal class RegistroAuditoriaConfig : IEntityTypeConfiguration<RegistroAuditoria>
{
    public void Configure(EntityTypeBuilder<RegistroAuditoria> b)
    {
        b.ToTable("Auditoria");
        b.Property(x => x.Operacao).HasMaxLength(100).IsRequired();
        b.Property(x => x.Entidade).HasMaxLength(100).IsRequired();
        b.Property(x => x.EntidadeId).HasMaxLength(100).IsRequired();
        b.Property(x => x.Justificativa).HasMaxLength(500);
        b.HasIndex(x => new { x.EmpresaId, x.OcorridoEmUtc });
        b.HasIndex(x => new { x.EmpresaId, x.Entidade, x.EntidadeId });
    }
}

internal class PlanoConfig : IEntityTypeConfiguration<Plano>
{
    public void Configure(EntityTypeBuilder<Plano> b)
    {
        b.Property(x => x.Nome).HasMaxLength(100).IsRequired();
        b.HasIndex(x => x.Nome).IsUnique();
    }
}

internal class AssinaturaConfig : IEntityTypeConfiguration<Assinatura>
{
    public void Configure(EntityTypeBuilder<Assinatura> b)
    {
        b.Property(x => x.ValorMensal).HasPrecision(18, 2);
        b.Property(x => x.CondicoesComerciais).HasMaxLength(1000);
        b.HasIndex(x => x.EmpresaId);
        b.HasOne(x => x.Plano).WithMany().HasForeignKey(x => x.PlanoId);
    }
}

internal class AssinaturaHistoricoConfig : IEntityTypeConfiguration<AssinaturaHistorico>
{
    public void Configure(EntityTypeBuilder<AssinaturaHistorico> b)
    {
        b.Property(x => x.Descricao).HasMaxLength(500).IsRequired();
        b.HasIndex(x => new { x.AssinaturaId, x.AlteradoEmUtc });
    }
}

internal class PromocaoConfig : IEntityTypeConfiguration<Promocao>
{
    public void Configure(EntityTypeBuilder<Promocao> b)
    {
        b.Property(x => x.Nome).HasMaxLength(150).IsRequired();
        b.Property(x => x.ValorDesconto).HasPrecision(18, 4).IsRequired();
        b.Property(x => x.TipoDesconto).IsRequired();
        b.Property(x => x.DataInicioUtc).IsRequired();
        b.Property(x => x.DataFimUtc).IsRequired();
        b.Property(x => x.Ativa).IsRequired();
        b.HasAlternateKey(x => new { x.EmpresaId, x.Id });
        b.HasIndex(x => new { x.EmpresaId, x.Ativa, x.DataInicioUtc, x.DataFimUtc });
        b.HasOne(x => x.Filial).WithMany().HasForeignKey(x => x.FilialId);
    }
}

internal class PromocaoProdutoConfig : IEntityTypeConfiguration<PromocaoProduto>
{
    public void Configure(EntityTypeBuilder<PromocaoProduto> b)
    {
        b.HasAlternateKey(x => new { x.EmpresaId, x.Id });
        b.HasIndex(x => new { x.PromocaoId, x.ProdutoId }).IsUnique();
        b.HasOne(x => x.Promocao)
            .WithMany(x => x.Produtos)
            .HasForeignKey(x => new { x.EmpresaId, x.PromocaoId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.Id });
        b.HasOne(x => x.Produto)
            .WithMany()
            .HasForeignKey(x => new { x.EmpresaId, x.ProdutoId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.Id });
    }
}

internal class PromocaoCategoriaConfig : IEntityTypeConfiguration<PromocaoCategoria>
{
    public void Configure(EntityTypeBuilder<PromocaoCategoria> b)
    {
        b.HasAlternateKey(x => new { x.EmpresaId, x.Id });
        b.HasIndex(x => new { x.PromocaoId, x.CategoriaId }).IsUnique();
        b.HasOne(x => x.Promocao)
            .WithMany(x => x.Categorias)
            .HasForeignKey(x => new { x.EmpresaId, x.PromocaoId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.Id });
        b.HasOne(x => x.Categoria)
            .WithMany()
            .HasForeignKey(x => new { x.EmpresaId, x.CategoriaId })
            .HasPrincipalKey(x => new { x.EmpresaId, x.Id });
    }
}
