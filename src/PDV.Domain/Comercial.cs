namespace PDV.Domain;

/// <summary>Condições comerciais de um produto dentro de uma filial.</summary>
public class CondicaoComercialProduto : EntidadeBase, IEmpresaScoped, IFilialScoped, IAuditavel
{
    public Guid EmpresaId { get; set; }
    public Guid FilialId { get; set; }
    public Guid ProdutoId { get; set; }
    public decimal? CustoMedio { get; set; }
    public decimal? UltimoCustoAquisicao { get; set; }
    public decimal? MarkupPercentual { get; set; }
    public decimal? PrecoVenda { get; set; }
    public Filial? Filial { get; set; }
    public Produto? Produto { get; set; }
}
