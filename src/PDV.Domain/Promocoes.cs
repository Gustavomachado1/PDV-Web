namespace PDV.Domain;

public enum TipoDescontoPromocao
{
    Percentual = 1,
    ValorFixo = 2
}

public class Promocao : EntidadeBase, IEmpresaScoped, IAuditavel
{
    public Guid EmpresaId { get; set; }
    public Guid? FilialId { get; set; }
    public string Nome { get; set; } = "";
    public TipoDescontoPromocao TipoDesconto { get; set; }
    public decimal ValorDesconto { get; set; }
    public DateTime DataInicioUtc { get; set; }
    public DateTime DataFimUtc { get; set; }
    public bool Ativa { get; set; } = true;
    public Filial? Filial { get; set; }
    public ICollection<PromocaoProduto> Produtos { get; set; } = [];
    public ICollection<PromocaoCategoria> Categorias { get; set; } = [];
}

public class PromocaoProduto : EntidadeBase, IEmpresaScoped, IAuditavel
{
    public Guid EmpresaId { get; set; }
    public Guid PromocaoId { get; set; }
    public Guid ProdutoId { get; set; }
    public Promocao? Promocao { get; set; }
    public Produto? Produto { get; set; }
}

public class PromocaoCategoria : EntidadeBase, IEmpresaScoped, IAuditavel
{
    public Guid EmpresaId { get; set; }
    public Guid PromocaoId { get; set; }
    public Guid CategoriaId { get; set; }
    public Promocao? Promocao { get; set; }
    public Categoria? Categoria { get; set; }
}
