using Microsoft.EntityFrameworkCore;
using PDV.Application;
using PDV.Domain;
using PDV.Infrastructure;

namespace PDV.API.Servicos;

public sealed class ComercialService(
    PdvDbContext db,
    IUsuarioAtual usuarioAtual,
    AutorizacaoPermissaoService autorizacao)
{
    private const string PermissaoGerenciar = "catalogo.gerenciar";
    private const decimal ValorMonetarioMaximo = 9999999999999999.99m;
    private const decimal MarkupMaximo = 99999999999999.9999m;

    public async Task<IReadOnlyList<FilialComercialDto>> ListarFiliaisAsync(CancellationToken ct)
    {
        var (usuarioId, empresaId) = await ExigirIdentidadeComPermissaoAsync(ct);
        return await db.UsuariosFiliais.AsNoTracking()
            .Where(x => x.UsuarioId == usuarioId && x.EmpresaId == empresaId)
            .Join(db.Filiais.AsNoTracking().Where(x => x.Ativa),
                vinculo => vinculo.FilialId,
                filial => filial.Id,
                (_, filial) => new FilialComercialDto(filial.Id, filial.Codigo, filial.Nome))
            .OrderBy(x => x.Nome)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<ProdutoComercialDto>> ListarProdutosAsync(Guid filialId, CancellationToken ct)
    {
        await ExigirAcessoAsync(filialId, ct);
        var produtos = await db.Produtos.AsNoTracking()
            .OrderBy(x => x.Descricao)
            .Select(x => new { x.Id, x.Descricao, x.UnidadeMedida, x.Status })
            .ToListAsync(ct);
        var condicoes = await db.CondicoesComerciaisProdutos.AsNoTracking()
            .Where(x => x.FilialId == filialId)
            .ToDictionaryAsync(x => x.ProdutoId, ct);

        return produtos.Select(produto =>
        {
            condicoes.TryGetValue(produto.Id, out var condicao);
            decimal? sugerido = condicao?.CustoMedio is decimal custo &&
                                condicao.MarkupPercentual is decimal markup
                ? CalcularPrecoSugerido(custo, markup)
                : null;
            return new ProdutoComercialDto(
                produto.Id, produto.Descricao, produto.UnidadeMedida, produto.Status,
                condicao?.CustoMedio, condicao?.UltimoCustoAquisicao,
                condicao?.MarkupPercentual, sugerido, condicao?.PrecoVenda);
        }).ToArray();
    }

    public async Task<ProdutoComercialDto> AtualizarAsync(
        Guid filialId, Guid produtoId, AtualizarCondicaoComercialRequest? request, CancellationToken ct)
    {
        await ExigirAcessoAsync(filialId, ct);
        if (request is null)
            throw ComercialException.Validacao("Informe as condições comerciais do produto.");
        ValidarValor(request.CustoMedio, "custoMedio", 2, ValorMonetarioMaximo);
        ValidarValor(request.UltimoCustoAquisicao, "ultimoCustoAquisicao", 2, ValorMonetarioMaximo);
        ValidarValor(request.PrecoVenda, "precoVenda", 2, ValorMonetarioMaximo);
        ValidarValor(request.MarkupPercentual, "markupPercentual", 4, MarkupMaximo);

        var produto = await db.Produtos.AsNoTracking()
            .Where(x => x.Id == produtoId)
            .Select(x => new { x.Id, x.Descricao, x.UnidadeMedida, x.Status })
            .SingleOrDefaultAsync(ct)
            ?? throw ComercialException.NaoEncontrado("O produto não foi encontrado nesta empresa.");

        var condicao = await db.CondicoesComerciaisProdutos
            .SingleOrDefaultAsync(x => x.FilialId == filialId && x.ProdutoId == produtoId, ct);
        if (condicao is null)
        {
            condicao = new CondicaoComercialProduto
            {
                EmpresaId = usuarioAtual.EmpresaId!.Value,
                FilialId = filialId,
                ProdutoId = produtoId
            };
            db.CondicoesComerciaisProdutos.Add(condicao);
        }

        condicao.CustoMedio = request.CustoMedio;
        condicao.UltimoCustoAquisicao = request.UltimoCustoAquisicao;
        condicao.MarkupPercentual = request.MarkupPercentual;
        condicao.PrecoVenda = request.PrecoVenda;
        await db.SaveChangesAsync(ct);

        decimal? precoSugerido = condicao.CustoMedio is decimal custo &&
                                 condicao.MarkupPercentual is decimal markup
            ? CalcularPrecoSugerido(custo, markup)
            : null;
        return new ProdutoComercialDto(
            produto.Id, produto.Descricao, produto.UnidadeMedida, produto.Status,
            condicao.CustoMedio, condicao.UltimoCustoAquisicao,
            condicao.MarkupPercentual, precoSugerido, condicao.PrecoVenda);
    }

    private async Task<(Guid UsuarioId, Guid EmpresaId)> ExigirIdentidadeComPermissaoAsync(CancellationToken ct)
    {
        var usuarioId = usuarioAtual.UsuarioId is Guid id && id != Guid.Empty
            ? id
            : throw ComercialException.NaoAutenticado("A sessão do usuário não está disponível.");
        var empresaId = usuarioAtual.EmpresaId is Guid empresa && empresa != Guid.Empty
            ? empresa
            : throw ComercialException.NaoAutenticado("A empresa da sessão não está disponível.");
        if (!await autorizacao.TemPermissaoAsync(usuarioId, PermissaoGerenciar, ct))
            throw ComercialException.Proibido("Seu usuário não tem permissão para gerenciar as condições comerciais.");
        return (usuarioId, empresaId);
    }

    private async Task ExigirAcessoAsync(Guid filialId, CancellationToken ct)
    {
        var (usuarioId, _) = await ExigirIdentidadeComPermissaoAsync(ct);
        if (!await db.Filiais.AnyAsync(x => x.Id == filialId && x.Ativa, ct) ||
            !await db.UsuariosFiliais.AnyAsync(x => x.UsuarioId == usuarioId && x.FilialId == filialId, ct))
            throw ComercialException.NaoEncontrado("A filial não foi encontrada para este usuário.");
    }

    private static decimal CalcularPrecoSugerido(decimal custo, decimal markup)
        => decimal.Round(custo * (1m + markup / 100m), 2, MidpointRounding.AwayFromZero);

    private static void ValidarValor(decimal? valor, string campo, int casasDecimais, decimal maximo)
    {
        if (valor is not decimal numero) return;
        if (numero < 0 || numero > maximo || decimal.Round(numero, casasDecimais, MidpointRounding.AwayFromZero) != numero)
            throw ComercialException.Validacao($"Informe {campo} como valor não negativo com até {casasDecimais} casas decimais.", campo);
    }
}

public sealed record FilialComercialDto(Guid Id, string Codigo, string Nome);
public sealed record ProdutoComercialDto(
    Guid ProdutoId, string Descricao, string UnidadeMedida, StatusProduto Status,
    decimal? CustoMedio, decimal? UltimoCustoAquisicao, decimal? MarkupPercentual,
    decimal? PrecoSugerido, decimal? PrecoVenda);
public sealed record AtualizarCondicaoComercialRequest(
    decimal? CustoMedio, decimal? UltimoCustoAquisicao, decimal? MarkupPercentual, decimal? PrecoVenda);

public sealed class ComercialException(int statusCode, string mensagem, string campo = "condicaoComercial")
    : Exception(mensagem)
{
    public int StatusCode { get; } = statusCode;
    public string Campo { get; } = campo;
    public static ComercialException Validacao(string mensagem, string campo = "condicaoComercial") => new(400, mensagem, campo);
    public static ComercialException NaoAutenticado(string mensagem) => new(401, mensagem);
    public static ComercialException Proibido(string mensagem) => new(403, mensagem);
    public static ComercialException NaoEncontrado(string mensagem) => new(404, mensagem);
}
