using Microsoft.EntityFrameworkCore;
using PDV.Application;
using PDV.Domain;
using PDV.Infrastructure;

namespace PDV.API.Servicos;

public sealed class PromocaoService(
    PdvDbContext db,
    IUsuarioAtual usuarioAtual,
    AutorizacaoPermissaoService autorizacao)
{
    private const string PermissaoGerenciar = "promocao.gerenciar";
    private const string PermissaoCatalogoGerenciar = "catalogo.gerenciar";

    public async Task<IReadOnlyList<PromocaoDto>> ListarAsync(Guid? filialId, CancellationToken ct)
    {
        await ExigirIdentidadeComPermissaoAsync(ct);
        var query = db.Promocoes.AsNoTracking()
            .Include(x => x.Produtos)
            .Include(x => x.Categorias)
            .AsQueryable();

        if (filialId.HasValue && filialId != Guid.Empty)
            query = query.Where(x => x.FilialId == null || x.FilialId == filialId.Value);

        var promocoes = await query.OrderBy(x => x.DataInicioUtc).ToListAsync(ct);

        return promocoes.Select(MapearDto).ToArray();
    }

    public async Task<PromocaoDto> ObterAsync(Guid id, CancellationToken ct)
    {
        await ExigirIdentidadeComPermissaoAsync(ct);
        var promocao = await db.Promocoes.AsNoTracking()
            .Include(x => x.Produtos)
            .Include(x => x.Categorias)
            .SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw PromocaoException.NaoEncontrado("A promoção não foi encontrada.");

        return MapearDto(promocao);
    }

    public async Task<PromocaoDto> CriarAsync(SalvarPromocaoRequest? request, CancellationToken ct)
    {
        var (_, empresaId) = await ExigirIdentidadeComPermissaoAsync(ct);
        ValidarRequest(request);

        if (request!.FilialId is Guid filialId && filialId != Guid.Empty)
        {
            if (!await db.Filiais.AnyAsync(x => x.Id == filialId && x.Ativa, ct))
                throw PromocaoException.Validacao("A filial informada não foi encontrada ou está inativa.", "filialId");
        }

        var produtosIds = request.ProdutoIds?.Distinct().ToArray() ?? [];
        if (produtosIds.Length > 0)
        {
            var countProdutos = await db.Produtos.AsNoTracking()
                .Where(x => produtosIds.Contains(x.Id))
                .CountAsync(ct);
            if (countProdutos != produtosIds.Length)
                throw PromocaoException.Validacao("Um ou mais produtos informados não foram encontrados.", "produtoIds");
        }

        var categoriasIds = request.CategoriaIds?.Distinct().ToArray() ?? [];
        if (categoriasIds.Length > 0)
        {
            var countCategorias = await db.Categorias.AsNoTracking()
                .Where(x => categoriasIds.Contains(x.Id))
                .CountAsync(ct);
            if (countCategorias != categoriasIds.Length)
                throw PromocaoException.Validacao("Uma ou mais categorias informadas não foram encontradas.", "categoriaIds");
        }

        var promocao = new Promocao
        {
            EmpresaId = empresaId,
            FilialId = request.FilialId == Guid.Empty ? null : request.FilialId,
            Nome = request.Nome.Trim(),
            TipoDesconto = request.TipoDesconto,
            ValorDesconto = request.ValorDesconto,
            DataInicioUtc = request.DataInicioUtc,
            DataFimUtc = request.DataFimUtc,
            Ativa = request.Ativa
        };

        foreach (var prodId in produtosIds)
        {
            promocao.Produtos.Add(new PromocaoProduto
            {
                EmpresaId = empresaId,
                ProdutoId = prodId
            });
        }

        foreach (var catId in categoriasIds)
        {
            promocao.Categorias.Add(new PromocaoCategoria
            {
                EmpresaId = empresaId,
                CategoriaId = catId
            });
        }

        db.Promocoes.Add(promocao);
        await db.SaveChangesAsync(ct);

        return await ObterAsync(promocao.Id, ct);
    }

    public async Task<PromocaoDto> AtualizarAsync(Guid id, SalvarPromocaoRequest? request, CancellationToken ct)
    {
        await ExigirIdentidadeComPermissaoAsync(ct);
        ValidarRequest(request);

        var promocao = await db.Promocoes
            .Include(x => x.Produtos)
            .Include(x => x.Categorias)
            .SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw PromocaoException.NaoEncontrado("A promoção não foi encontrada.");

        if (request!.FilialId is Guid filialId && filialId != Guid.Empty)
        {
            if (!await db.Filiais.AnyAsync(x => x.Id == filialId && x.Ativa, ct))
                throw PromocaoException.Validacao("A filial informada não foi encontrada ou está inativa.", "filialId");
        }

        var produtosIds = request.ProdutoIds?.Distinct().ToArray() ?? [];
        if (produtosIds.Length > 0)
        {
            var countProdutos = await db.Produtos.AsNoTracking()
                .Where(x => produtosIds.Contains(x.Id))
                .CountAsync(ct);
            if (countProdutos != produtosIds.Length)
                throw PromocaoException.Validacao("Um ou mais produtos informados não foram encontrados.", "produtoIds");
        }

        var categoriasIds = request.CategoriaIds?.Distinct().ToArray() ?? [];
        if (categoriasIds.Length > 0)
        {
            var countCategorias = await db.Categorias.AsNoTracking()
                .Where(x => categoriasIds.Contains(x.Id))
                .CountAsync(ct);
            if (countCategorias != categoriasIds.Length)
                throw PromocaoException.Validacao("Uma ou mais categorias informadas não foram encontradas.", "categoriaIds");
        }

        promocao.FilialId = request.FilialId == Guid.Empty ? null : request.FilialId;
        promocao.Nome = request.Nome.Trim();
        promocao.TipoDesconto = request.TipoDesconto;
        promocao.ValorDesconto = request.ValorDesconto;
        promocao.DataInicioUtc = request.DataInicioUtc;
        promocao.DataFimUtc = request.DataFimUtc;
        promocao.Ativa = request.Ativa;

        // Sync products
        var produtosAtuais = promocao.Produtos.ToList();
        foreach (var prod in produtosAtuais)
        {
            if (!produtosIds.Contains(prod.ProdutoId))
                db.PromocoesProdutos.Remove(prod);
        }
        foreach (var prodId in produtosIds)
        {
            if (!produtosAtuais.Any(x => x.ProdutoId == prodId))
            {
                promocao.Produtos.Add(new PromocaoProduto
                {
                    EmpresaId = promocao.EmpresaId,
                    PromocaoId = promocao.Id,
                    ProdutoId = prodId
                });
            }
        }

        // Sync categories
        var categoriasAtuais = promocao.Categorias.ToList();
        foreach (var cat in categoriasAtuais)
        {
            if (!categoriasIds.Contains(cat.CategoriaId))
                db.PromocoesCategorias.Remove(cat);
        }
        foreach (var catId in categoriasIds)
        {
            if (!categoriasAtuais.Any(x => x.CategoriaId == catId))
            {
                promocao.Categorias.Add(new PromocaoCategoria
                {
                    EmpresaId = promocao.EmpresaId,
                    PromocaoId = promocao.Id,
                    CategoriaId = catId
                });
            }
        }

        await db.SaveChangesAsync(ct);
        return await ObterAsync(promocao.Id, ct);
    }

    public async Task RemoverAsync(Guid id, CancellationToken ct)
    {
        await ExigirIdentidadeComPermissaoAsync(ct);
        var promocao = await db.Promocoes
            .Include(x => x.Produtos)
            .Include(x => x.Categorias)
            .SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw PromocaoException.NaoEncontrado("A promoção não foi encontrada.");

        db.PromocoesProdutos.RemoveRange(promocao.Produtos);
        db.PromocoesCategorias.RemoveRange(promocao.Categorias);
        db.Promocoes.Remove(promocao);
        await db.SaveChangesAsync(ct);
    }

    private async Task<(Guid UsuarioId, Guid EmpresaId)> ExigirIdentidadeComPermissaoAsync(CancellationToken ct)
    {
        var usuarioId = usuarioAtual.UsuarioId is Guid id && id != Guid.Empty
            ? id
            : throw PromocaoException.NaoAutenticado("A sessão do usuário não está disponível.");
        var empresaId = usuarioAtual.EmpresaId is Guid empresa && empresa != Guid.Empty
            ? empresa
            : throw PromocaoException.NaoAutenticado("A empresa da sessão não está disponível.");
        
        var temPermissao = await autorizacao.TemPermissaoAsync(usuarioId, PermissaoGerenciar, ct) ||
                           await autorizacao.TemPermissaoAsync(usuarioId, PermissaoCatalogoGerenciar, ct);
        if (!temPermissao)
            throw PromocaoException.Proibido("Seu usuário não tem permissão para gerenciar promoções.");

        return (usuarioId, empresaId);
    }

    private static void ValidarRequest(SalvarPromocaoRequest? request)
    {
        if (request is null)
            throw PromocaoException.Validacao("Informe os dados da promoção.");
        if (string.IsNullOrWhiteSpace(request.Nome) || request.Nome.Trim().Length > 150)
            throw PromocaoException.Validacao("Informe um nome de promoção com até 150 caracteres.", "nome");
        if (!Enum.IsDefined(typeof(TipoDescontoPromocao), request.TipoDesconto))
            throw PromocaoException.Validacao("Informe um tipo de desconto válido.", "tipoDesconto");
        if (request.ValorDesconto <= 0 || request.ValorDesconto > 999999999999.9999m)
            throw PromocaoException.Validacao("Informe um valor de desconto positivo válido.", "valorDesconto");
        if (request.TipoDesconto == TipoDescontoPromocao.Percentual && request.ValorDesconto > 100m)
            throw PromocaoException.Validacao("O desconto percentual não pode ser superior a 100%.", "valorDesconto");
        if (request.DataFimUtc < request.DataInicioUtc)
            throw PromocaoException.Validacao("A data de término não pode ser anterior à data de início.", "dataFimUtc");
    }

    private static PromocaoDto MapearDto(Promocao p) => new(
        p.Id,
        p.FilialId,
        p.Nome,
        p.TipoDesconto,
        p.ValorDesconto,
        p.DataInicioUtc,
        p.DataFimUtc,
        p.Ativa,
        p.Produtos.Select(x => x.ProdutoId).ToArray(),
        p.Categorias.Select(x => x.CategoriaId).ToArray());
}

public sealed record PromocaoDto(
    Guid Id,
    Guid? FilialId,
    string Nome,
    TipoDescontoPromocao TipoDesconto,
    decimal ValorDesconto,
    DateTime DataInicioUtc,
    DateTime DataFimUtc,
    bool Ativa,
    IReadOnlyList<Guid> ProdutoIds,
    IReadOnlyList<Guid> CategoriaIds);

public sealed record SalvarPromocaoRequest(
    Guid? FilialId,
    string Nome,
    TipoDescontoPromocao TipoDesconto,
    decimal ValorDesconto,
    DateTime DataInicioUtc,
    DateTime DataFimUtc,
    bool Ativa,
    IReadOnlyList<Guid>? ProdutoIds,
    IReadOnlyList<Guid>? CategoriaIds);

public sealed class PromocaoException(int statusCode, string mensagem, string campo = "promocao")
    : Exception(mensagem)
{
    public int StatusCode { get; } = statusCode;
    public string Campo { get; } = campo;
    public static PromocaoException Validacao(string mensagem, string campo = "promocao") => new(400, mensagem, campo);
    public static PromocaoException NaoAutenticado(string mensagem) => new(401, mensagem);
    public static PromocaoException Proibido(string mensagem) => new(403, mensagem);
    public static PromocaoException NaoEncontrado(string mensagem) => new(404, mensagem);
}
