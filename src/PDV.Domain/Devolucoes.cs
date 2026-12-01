namespace PDV.Domain;

public enum DestinoItemDevolvido { ReintegrarEstoque = 1, Descartar = 2 }

public class DevolucaoVenda : EntidadeBase, IEmpresaScoped, IFilialScoped, IAuditavel
{
    public Guid EmpresaId { get; set; }
    public Guid FilialId { get; set; }
    public Guid VendaId { get; set; }
    public Guid OperacaoCaixaId { get; set; }
    public Guid UsuarioId { get; set; }
    public string Motivo { get; set; } = "";
    public DateTime DevolvidaEmUtc { get; set; } = DateTime.UtcNow;
    public bool EstornoFinanceiroConfirmado { get; set; }
}

public class ItemDevolucaoVenda : EntidadeBase, IEmpresaScoped, IFilialScoped, IAuditavel
{
    public Guid EmpresaId { get; set; }
    public Guid FilialId { get; set; }
    public Guid DevolucaoVendaId { get; set; }
    public Guid ItemVendaId { get; set; }
    public Guid ProdutoId { get; set; }
    public string DescricaoProduto { get; set; } = "";
    public decimal Quantidade { get; set; }
    public decimal PrecoUnitario { get; set; }
    public decimal Subtotal { get; set; }
    public DestinoItemDevolvido Destino { get; set; }
}

public class PagamentoDevolucaoVenda : EntidadeBase, IEmpresaScoped, IFilialScoped, IAuditavel
{
    public Guid EmpresaId { get; set; }
    public Guid FilialId { get; set; }
    public Guid DevolucaoVendaId { get; set; }
    public FormaPagamento Forma { get; set; }
    public decimal Valor { get; set; }
    public bool EstornoExternoConfirmado { get; set; }
}
