namespace PDV.Domain;

public class Caixa : EntidadeBase, IEmpresaScoped, IFilialScoped, IAuditavel
{
    public Guid EmpresaId { get; set; }
    public Guid FilialId { get; set; }
    public string Codigo { get; set; } = "";
    public string Nome { get; set; } = "";
    public bool Ativo { get; set; } = true;
}

/// <summary>Políticas de recebimento e composição dos pagamentos para uma filial.</summary>
public class ConfiguracaoPagamentoFilial : EntidadeBase, IEmpresaScoped, IFilialScoped, IAuditavel
{
    public Guid EmpresaId { get; set; }
    public Guid FilialId { get; set; }
    public bool PermitePagamentoDividido { get; set; }
    public bool ExigeRecebidoDinheiro { get; set; }
    public bool ExigeRecebidoPix { get; set; }
    public bool ExigeRecebidoCredito { get; set; }
    public bool ExigeRecebidoDebito { get; set; }
}

/// <summary>Período de operação de um caixa. O fechamento será registrado em etapa posterior.</summary>
public class OperacaoCaixa : EntidadeBase, IEmpresaScoped, IFilialScoped, IAuditavel
{
    public Guid EmpresaId { get; set; }
    public Guid FilialId { get; set; }
    public Guid CaixaId { get; set; }
    public Guid UsuarioAberturaId { get; set; }
    public DateTime AbertoEmUtc { get; set; } = DateTime.UtcNow;
    public decimal ValorInicial { get; set; }
    public DateTime? EncerradoEmUtc { get; set; }
    public Guid? UsuarioEncerramentoId { get; set; }
    public decimal? DinheiroEsperado { get; set; }
    public decimal? PixEsperado { get; set; }
    public decimal? CreditoEsperado { get; set; }
    public decimal? DebitoEsperado { get; set; }
    public decimal? DinheiroDeclarado { get; set; }
    public decimal? PixDeclarado { get; set; }
    public decimal? CreditoDeclarado { get; set; }
    public decimal? DebitoDeclarado { get; set; }
    public string? JustificativaFechamento { get; set; }
}

public enum TipoMovimentacaoCaixa { Suprimento = 1, Sangria = 2 }

public class MovimentacaoCaixa : EntidadeBase, IEmpresaScoped, IFilialScoped, IAuditavel
{
    public Guid EmpresaId { get; set; }
    public Guid FilialId { get; set; }
    public Guid OperacaoCaixaId { get; set; }
    public Guid UsuarioId { get; set; }
    public TipoMovimentacaoCaixa Tipo { get; set; }
    public decimal Valor { get; set; }
    public string Justificativa { get; set; } = "";
    public DateTime OcorridaEmUtc { get; set; } = DateTime.UtcNow;
}

public enum StatusVenda { EmAndamento = 1, Suspensa = 2, Finalizada = 3, Cancelada = 4 }

/// <summary>Venda persistida durante a operação do PDV; não reserva estoque.</summary>
public class Venda : EntidadeBase, IEmpresaScoped, IFilialScoped, IAuditavel
{
    public Guid EmpresaId { get; set; }
    public Guid FilialId { get; set; }
    public Guid OperacaoCaixaId { get; set; }
    public Guid OperadorId { get; set; }
    public Guid? ClienteId { get; set; }
    public StatusVenda Status { get; set; } = StatusVenda.EmAndamento;
    public DateTime IniciadaEmUtc { get; set; } = DateTime.UtcNow;
    public DateTime? FinalizadaEmUtc { get; set; }
    public DateTime? CanceladaEmUtc { get; set; }
    public Guid? CanceladaPorId { get; set; }
    public string? JustificativaCancelamento { get; set; }
    public bool EstornoFinanceiroConfirmado { get; set; }
    public DateTime? SuspensaEmUtc { get; set; }
    public ICollection<ItemVenda> Itens { get; set; } = [];
}

/// <summary>Cadastro operacional de cliente, compartilhado entre filiais da empresa.</summary>
public class Cliente : EntidadeBase, IEmpresaScoped, IAuditavel
{
    public Guid EmpresaId { get; set; }
    public string Nome { get; set; } = "";
    public string? Documento { get; set; }
    public string? Telefone { get; set; }
    public string? Email { get; set; }
    public decimal SaldoCredito { get; set; }
    public bool Ativo { get; set; } = true;
}

public enum TipoMovimentoCreditoCliente
{
    GeracaoDevolucao = 1,
    UtilizacaoVenda = 2,
    RestauracaoCancelamento = 3,
    AjusteManual = 4
}

public class MovimentoCreditoCliente : EntidadeBase, IEmpresaScoped, IAuditavel
{
    public Guid EmpresaId { get; set; }
    public Guid ClienteId { get; set; }
    public Guid? DevolucaoVendaId { get; set; }
    public Guid? VendaId { get; set; }
    public Guid UsuarioId { get; set; }
    public TipoMovimentoCreditoCliente Tipo { get; set; }
    public decimal Valor { get; set; }
    public decimal SaldoAnterior { get; set; }
    public decimal SaldoResultante { get; set; }
    public string? Justificativa { get; set; }
    public DateTime OcorridoEmUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>Snapshot do preço vigente no instante em que o produto entrou no carrinho.</summary>
public class ItemVenda : EntidadeBase, IEmpresaScoped, IFilialScoped, IAuditavel
{
    public Guid EmpresaId { get; set; }
    public Guid FilialId { get; set; }
    public Guid VendaId { get; set; }
    public Guid ProdutoId { get; set; }
    public string DescricaoProduto { get; set; } = "";
    public string UnidadeMedida { get; set; } = "";
    public bool Pesavel { get; set; }
    public int PrecisaoQuantidade { get; set; }
    public bool Cortesia { get; set; }
    public decimal Quantidade { get; set; }
    public decimal PrecoUnitario { get; set; }
    public decimal Subtotal { get; set; }
    public bool Removido { get; set; }
    public DateTime? RemovidoEmUtc { get; set; }
    public Guid? RemovidoPorId { get; set; }
    public Guid? AutorizadorId { get; set; }
    public Guid? AutorizacaoOperacaoId { get; set; }
    public string? JustificativaRemocao { get; set; }
}

public enum FormaPagamento { Dinheiro = 1, Pix = 2, Credito = 3, Debito = 4, CreditoCliente = 5, ValeTroca = 6 }

/// <summary>Pagamento registrado para uma venda finalizada.</summary>
public class PagamentoVenda : EntidadeBase, IEmpresaScoped, IFilialScoped, IAuditavel
{
    public Guid EmpresaId { get; set; }
    public Guid FilialId { get; set; }
    public Guid VendaId { get; set; }
    public FormaPagamento Forma { get; set; }
    public decimal Valor { get; set; }
    public decimal? ValorRecebido { get; set; }
    public bool Estorno { get; set; }
    public Guid? ValeTrocaId { get; set; }
}
