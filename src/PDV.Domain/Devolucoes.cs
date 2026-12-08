namespace PDV.Domain;

public enum DestinoItemDevolvido { ReintegrarEstoque = 1, Descartar = 2 }

public class MotivoDevolucao : EntidadeBase, IEmpresaScoped, IAuditavel
{
    public Guid EmpresaId { get; set; }
    public string Nome { get; set; } = "";
    public bool Padrao { get; set; }
    public bool Ativo { get; set; } = true;
}

public class PoliticaDevolucao : EntidadeBase, IEmpresaScoped, IAuditavel
{
    public Guid EmpresaId { get; set; }
    public int PrazoDias { get; set; } = 30;
    public bool PermiteForaDoPrazo { get; set; }
    public bool PermiteAposFechamento { get; set; }
    public int ValidadeValeTrocaDias { get; set; } = 180;
    public bool PermiteUsoParcialValeTroca { get; set; } = true;
    public int LimiteValesTrocaPorVenda { get; set; } = 1;
}

public class DevolucaoVenda : EntidadeBase, IEmpresaScoped, IFilialScoped, IAuditavel
{
    public Guid EmpresaId { get; set; }
    public Guid FilialId { get; set; }
    public Guid VendaId { get; set; }
    public Guid OperacaoCaixaId { get; set; }
    public Guid UsuarioId { get; set; }
    public Guid? MotivoDevolucaoId { get; set; }
    public string Motivo { get; set; } = "";
    public DateTime DevolvidaEmUtc { get; set; } = DateTime.UtcNow;
    public bool EstornoFinanceiroConfirmado { get; set; }
    public bool ForaDoPrazo { get; set; }
    public string? JustificativaForaDoPrazo { get; set; }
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
    public Guid? ValeTrocaId { get; set; }
}

public enum SituacaoValeTroca
{
    Disponivel = 1,
    UtilizadoParcialmente = 2,
    Utilizado = 3,
    Cancelado = 4
}

public enum TipoMovimentoValeTroca
{
    Emissao = 1,
    Utilizacao = 2,
    ReemissaoSaldo = 3,
    RestauracaoCancelamento = 4,
    Cancelamento = 5,
    RestauracaoDevolucao = 6
}

public class ValeTroca : EntidadeBase, IEmpresaScoped, IAuditavel
{
    public Guid EmpresaId { get; set; }
    public Guid FilialEmissaoId { get; set; }
    public Guid DevolucaoVendaId { get; set; }
    public Guid? ClienteId { get; set; }
    public Guid? ValeOrigemId { get; set; }
    public string Codigo { get; set; } = "";
    public decimal Saldo { get; set; }
    public DateTime EmitidoEmUtc { get; set; }
    public DateTime ValidoAteUtc { get; set; }
    public SituacaoValeTroca Situacao { get; set; } = SituacaoValeTroca.Disponivel;
}

public class MovimentoValeTroca : EntidadeBase, IEmpresaScoped, IAuditavel
{
    public Guid EmpresaId { get; set; }
    public Guid ValeTrocaId { get; set; }
    public Guid? VendaId { get; set; }
    public Guid? DevolucaoVendaId { get; set; }
    public Guid UsuarioId { get; set; }
    public Guid OperacaoId { get; set; }
    public TipoMovimentoValeTroca Tipo { get; set; }
    public decimal Valor { get; set; }
    public decimal SaldoAnterior { get; set; }
    public decimal SaldoResultante { get; set; }
    public DateTime OcorridoEmUtc { get; set; } = DateTime.UtcNow;
}
