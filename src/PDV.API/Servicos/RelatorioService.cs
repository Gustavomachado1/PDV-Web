using Microsoft.EntityFrameworkCore;
using PDV.Application;
using PDV.Domain;
using PDV.Infrastructure;

namespace PDV.API.Servicos;

public sealed class RelatorioService(
    PdvDbContext db,
    IUsuarioAtual usuarioAtual,
    AutorizacaoPermissaoService autorizacao)
{
    public async Task<RelatorioVendasDto> VendasAsync(
        Guid filialId, DateTime deUtc, DateTime ateUtcExclusivo, CancellationToken ct)
    {
        var usuarioId = usuarioAtual.UsuarioId is Guid id && id != Guid.Empty
            ? id : throw PdvException.NaoAutenticado("A sessão do usuário não está disponível.");
        if (usuarioAtual.EmpresaId is not Guid empresaId || empresaId == Guid.Empty)
            throw PdvException.NaoAutenticado("A empresa da sessão não está disponível.");
        if (!await autorizacao.TemPermissaoAsync(usuarioId, "caixa.consultar", ct))
            throw PdvException.Proibido("Seu usuário não tem permissão para consultar este relatório.");
        if (!await db.UsuariosFiliais.AnyAsync(x => x.UsuarioId == usuarioId && x.FilialId == filialId, ct))
            throw PdvException.NaoEncontrado("A filial não foi encontrada para este usuário.");
        if (deUtc.Kind != DateTimeKind.Utc || ateUtcExclusivo.Kind != DateTimeKind.Utc ||
            deUtc >= ateUtcExclusivo || ateUtcExclusivo - deUtc > TimeSpan.FromDays(90))
            throw PdvException.Validacao("Informe um intervalo UTC válido de até 90 dias.", "periodo");

        var vendas = await db.Vendas.AsNoTracking()
            .Where(x => x.FilialId == filialId && x.Status == StatusVenda.Finalizada &&
                x.FinalizadaEmUtc >= deUtc && x.FinalizadaEmUtc < ateUtcExclusivo)
            .Select(x => new { x.Id, x.OperadorId })
            .Take(10001)
            .ToListAsync(ct);
        if (vendas.Count > 10000)
            throw PdvException.Validacao("O intervalo contém mais de 10.000 vendas. Reduza o período.", "periodo");
        if (vendas.Count == 0)
            return new RelatorioVendasDto(deUtc, ateUtcExclusivo, 0, 0m, [], [], []);

        var ids = vendas.Select(x => x.Id).ToArray();
        var pagamentos = await db.PagamentosVenda.AsNoTracking().Where(x => ids.Contains(x.VendaId))
            .Select(x => new { x.VendaId, x.Forma, x.Valor }).ToListAsync(ct);
        var itens = await db.ItensVenda.AsNoTracking().Where(x => ids.Contains(x.VendaId) && !x.Removido)
            .GroupBy(x => new { x.ProdutoId, x.DescricaoProduto, x.UnidadeMedida })
            .Select(g => new ProdutoVendidoDto(g.Key.ProdutoId, g.Key.DescricaoProduto, g.Key.UnidadeMedida,
                g.Sum(x => x.Quantidade), g.Sum(x => x.Subtotal)))
            .OrderByDescending(x => x.Total)
            .Take(100)
            .ToListAsync(ct);
        var usuarioIds = vendas.Select(x => x.OperadorId).Distinct().ToArray();
        var nomes = await db.Usuarios.AsNoTracking().Where(x => usuarioIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.Nome, ct);
        var porOperador = vendas.GroupBy(x => x.OperadorId).Select(g =>
        {
            var vendaIds = g.Select(x => x.Id).ToHashSet();
            return new VendasPorOperadorDto(g.Key, nomes.GetValueOrDefault(g.Key, "Usuário"), g.Count(),
                pagamentos.Where(x => vendaIds.Contains(x.VendaId)).Sum(x => x.Valor));
        }).OrderByDescending(x => x.Total).ToArray();
        var porForma = pagamentos.GroupBy(x => x.Forma)
            .Select(g => new TotalPorPagamentoDto(g.Key, g.Sum(x => x.Valor)))
            .OrderBy(x => x.Forma).ToArray();

        return new RelatorioVendasDto(deUtc, ateUtcExclusivo, vendas.Count,
            pagamentos.Sum(x => x.Valor), porOperador, itens, porForma);
    }
}

public sealed record RelatorioVendasDto(DateTime DeUtc, DateTime AteUtcExclusivo,
    int QuantidadeVendas, decimal TotalVendido,
    IReadOnlyList<VendasPorOperadorDto> PorOperador,
    IReadOnlyList<ProdutoVendidoDto> Produtos,
    IReadOnlyList<TotalPorPagamentoDto> PorFormaPagamento);
public sealed record VendasPorOperadorDto(Guid OperadorId, string Operador, int QuantidadeVendas, decimal Total);
public sealed record ProdutoVendidoDto(Guid ProdutoId, string Descricao, string UnidadeMedida, decimal Quantidade, decimal Total);
public sealed record TotalPorPagamentoDto(FormaPagamento Forma, decimal Total);
