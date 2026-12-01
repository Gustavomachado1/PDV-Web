using System.Data;
using Microsoft.EntityFrameworkCore;
using PDV.Application;
using PDV.Domain;
using PDV.Infrastructure;

namespace PDV.API.Servicos;

public sealed class DevolucaoService(PdvDbContext db, IUsuarioAtual atual, AutorizacaoPermissaoService autorizacao)
{
    public async Task<DevolucaoVendaDto> ObterVendaAsync(Guid vendaId, CancellationToken ct)
    {
        var (uid, empresaId) = await ExigirPermissaoAsync(ct);
        var venda = await db.Vendas.AsNoTracking().SingleOrDefaultAsync(x => x.Id == vendaId &&
            x.Status == StatusVenda.Finalizada, ct) ?? throw new DevolucaoException(404, "Venda finalizada não encontrada.");
        if (venda.FinalizadaEmUtc is null || venda.FinalizadaEmUtc < DateTime.UtcNow.AddDays(-30))
            throw new DevolucaoException(409, "A venda está fora do prazo inicial de devolução de 30 dias.");
        var operacao = await db.OperacoesCaixa.AsNoTracking().SingleOrDefaultAsync(x => x.Id == venda.OperacaoCaixaId && x.EncerradoEmUtc == null, ct)
            ?? throw new DevolucaoException(409, "O caixa original precisa estar aberto para registrar a devolução.");
        if (!await db.UsuariosFiliais.AnyAsync(x => x.UsuarioId == uid && x.FilialId == venda.FilialId, ct))
            throw new DevolucaoException(404, "Venda não encontrada.");
        var items = await db.ItensVenda.AsNoTracking().Where(x => x.VendaId == venda.Id && !x.Removido).ToListAsync(ct);
        var devolvidos = await db.ItensDevolucoesVendas.AsNoTracking().Where(x => x.EmpresaId == empresaId &&
            items.Select(i => i.Id).Contains(x.ItemVendaId)).GroupBy(x => x.ItemVendaId)
            .ToDictionaryAsync(g => g.Key, g => g.Sum(i => i.Quantidade), ct);
        return new DevolucaoVendaDto(venda.Id, venda.FinalizadaEmUtc.Value,
            items.Select(i => new ItemDevolucaoDto(i.Id, i.DescricaoProduto, i.UnidadeMedida,
                i.Quantidade, devolvidos.GetValueOrDefault(i.Id), i.PrecoUnitario)).ToArray());
    }

    public async Task<DevolucaoConcluidaDto> RegistrarAsync(Guid vendaId, RegistrarDevolucaoRequest? request, CancellationToken ct)
    {
        var (uid, empresaId) = await ExigirPermissaoAsync(ct);
        if (request is null || string.IsNullOrWhiteSpace(request.Motivo) || request.Motivo.Trim().Length > 500 ||
            request.Itens is null || request.Itens.Count == 0 || request.Itens.Any(i => i.Quantidade <= 0 || !Enum.IsDefined(i.Destino)) ||
            !request.ConfirmouEstornoFinanceiro)
            throw new DevolucaoException(400, "Informe motivo, itens, destino de cada item e confirme a regularização financeira.");

        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var venda = await db.Vendas.SingleOrDefaultAsync(x => x.Id == vendaId && x.Status == StatusVenda.Finalizada, ct)
            ?? throw new DevolucaoException(404, "Venda finalizada não encontrada.");
        if (venda.FinalizadaEmUtc is null || venda.FinalizadaEmUtc < DateTime.UtcNow.AddDays(-30))
            throw new DevolucaoException(409, "A venda está fora do prazo inicial de devolução de 30 dias.");
        var operacao = await db.OperacoesCaixa.SingleOrDefaultAsync(x => x.Id == venda.OperacaoCaixaId && x.EncerradoEmUtc == null, ct)
            ?? throw new DevolucaoException(409, "O caixa original precisa estar aberto para registrar a devolução.");
        if (!await db.UsuariosFiliais.AnyAsync(x => x.UsuarioId == uid && x.FilialId == venda.FilialId, ct))
            throw new DevolucaoException(404, "Venda não encontrada.");
        var solicitados = request.Itens.GroupBy(i => i.ItemVendaId).ToDictionary(g => g.Key,
            g => new ItemDevolucaoSolicitado(g.Key, g.Sum(i => i.Quantidade), g.First().Destino));
        if (solicitados.Count != request.Itens.Count)
            throw new DevolucaoException(400, "Informe cada item uma única vez.");
        var itensOriginais = await db.ItensVenda.Where(x => x.VendaId == venda.Id && !x.Removido).ToDictionaryAsync(x => x.Id, ct);
        var jaDevolvidos = await (from item in db.ItensDevolucoesVendas
                                  join historicoDevolucao in db.DevolucoesVendas on item.DevolucaoVendaId equals historicoDevolucao.Id
                                  where historicoDevolucao.VendaId == venda.Id
                                  group item by item.ItemVendaId into g
                                  select new { ItemId = g.Key, Quantidade = g.Sum(x => x.Quantidade) })
            .ToDictionaryAsync(x => x.ItemId, x => x.Quantidade, ct);
        decimal total = 0m;
        foreach (var (itemId, solicitado) in solicitados)
        {
            if (!itensOriginais.TryGetValue(itemId, out var item)) throw new DevolucaoException(400, "Item não pertence à venda original.");
            var devolvida = jaDevolvidos.GetValueOrDefault(itemId);
            if (solicitado.Quantidade > item.Quantidade - devolvida ||
                decimal.Round(solicitado.Quantidade, item.PrecisaoQuantidade) != solicitado.Quantidade)
                throw new DevolucaoException(409, $"Quantidade de devolução excede o saldo do item {item.DescricaoProduto}.");
            total += decimal.Round(item.PrecoUnitario * solicitado.Quantidade, 2, MidpointRounding.AwayFromZero);
        }
        if (total <= 0) throw new DevolucaoException(400, "O total da devolução precisa ser maior que zero.");

        var pagosOriginais = await db.PagamentosVenda.Where(x => x.VendaId == venda.Id && !x.Estorno)
            .GroupBy(x => x.Forma).Select(g => new { Forma = g.Key, Valor = g.Sum(p => p.Valor) }).ToListAsync(ct);
        var estornados = await db.PagamentosVenda.Where(x => x.VendaId == venda.Id && x.Estorno)
            .GroupBy(x => x.Forma).Select(g => new { Forma = g.Key, Valor = g.Sum(p => p.Valor) }).ToDictionaryAsync(x => x.Forma, x => x.Valor, ct);
        var devolucao = new DevolucaoVenda
        {
            EmpresaId = empresaId, FilialId = venda.FilialId, VendaId = venda.Id,
            OperacaoCaixaId = operacao.Id, UsuarioId = uid, Motivo = request.Motivo.Trim(),
            EstornoFinanceiroConfirmado = true, DevolvidaEmUtc = DateTime.UtcNow
        };
        db.DevolucoesVendas.Add(devolucao);
        foreach (var (itemId, solicitado) in solicitados)
        {
            var item = itensOriginais[itemId];
            var subtotal = decimal.Round(item.PrecoUnitario * solicitado.Quantidade, 2, MidpointRounding.AwayFromZero);
            db.ItensDevolucoesVendas.Add(new ItemDevolucaoVenda
            {
                EmpresaId = empresaId, FilialId = venda.FilialId, DevolucaoVendaId = devolucao.Id,
                ItemVendaId = item.Id, ProdutoId = item.ProdutoId, DescricaoProduto = item.DescricaoProduto,
                Quantidade = solicitado.Quantidade, PrecoUnitario = item.PrecoUnitario,
                Subtotal = subtotal, Destino = solicitado.Destino
            });
            if (solicitado.Destino == DestinoItemDevolvido.ReintegrarEstoque)
            {
                var saldo = await db.SaldosEstoque.SingleOrDefaultAsync(x => x.FilialId == venda.FilialId && x.ProdutoId == item.ProdutoId, ct)
                    ?? throw new DevolucaoException(409, $"Saldo de estoque não configurado para {item.DescricaoProduto}.");
                var anterior = saldo.Quantidade;
                saldo.Quantidade += solicitado.Quantidade;
                db.MovimentosEstoque.Add(new MovimentoEstoque
                {
                    EmpresaId = empresaId, FilialId = venda.FilialId, ProdutoId = item.ProdutoId, SolicitanteId = uid,
                    Tipo = TipoMovimentoEstoque.EntradaDevolucao, Situacao = SituacaoMovimentoEstoque.Concluido,
                    Quantidade = solicitado.Quantidade, SaldoAnterior = anterior, SaldoResultante = saldo.Quantidade,
                    Justificativa = $"Devolução {devolucao.Id}: {request.Motivo.Trim()}",
                    SolicitadoEmUtc = devolucao.DevolvidaEmUtc, ConcluidoEmUtc = devolucao.DevolvidaEmUtc
                });
            }
        }

        var restante = total;
        foreach (var pagamento in pagosOriginais.OrderBy(x => x.Forma))
        {
            var disponivel = pagamento.Valor - estornados.GetValueOrDefault(pagamento.Forma);
            var valor = Math.Min(restante, disponivel);
            if (valor <= 0) continue;
            db.PagamentosVenda.Add(new PagamentoVenda { EmpresaId = empresaId, FilialId = venda.FilialId,
                VendaId = venda.Id, Forma = pagamento.Forma, Valor = valor, Estorno = true });
            db.PagamentosDevolucoesVendas.Add(new PagamentoDevolucaoVenda { EmpresaId = empresaId,
                FilialId = venda.FilialId, DevolucaoVendaId = devolucao.Id, Forma = pagamento.Forma,
                Valor = valor, EstornoExternoConfirmado = true });
            restante -= valor;
        }
        if (restante > 0) throw new DevolucaoException(409, "O valor devolvido excede os pagamentos originais ainda disponíveis.");
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new DevolucaoConcluidaDto(devolucao.Id, total, devolucao.DevolvidaEmUtc);
    }

    private async Task<(Guid UsuarioId, Guid EmpresaId)> ExigirPermissaoAsync(CancellationToken ct)
    {
        var uid = atual.UsuarioId is Guid id && id != Guid.Empty ? id : throw new DevolucaoException(401, "Sessão inválida.");
        var empresa = atual.EmpresaId is Guid eid && eid != Guid.Empty ? eid : throw new DevolucaoException(401, "Empresa da sessão indisponível.");
        if (!await autorizacao.TemPermissaoAsync(uid, "venda.devolver", ct)) throw new DevolucaoException(403, "Sem permissão para registrar devoluções.");
        return (uid, empresa);
    }
}

public sealed record ItemDevolucaoSolicitado(Guid ItemVendaId, decimal Quantidade, DestinoItemDevolvido Destino);
public sealed record RegistrarDevolucaoRequest(string Motivo, IReadOnlyList<ItemDevolucaoSolicitado> Itens, bool ConfirmouEstornoFinanceiro);
public sealed record ItemDevolucaoDto(Guid ItemVendaId, string Descricao, string Unidade, decimal Vendida, decimal JaDevolvida, decimal PrecoUnitario);
public sealed record DevolucaoVendaDto(Guid VendaId, DateTime FinalizadaEmUtc, IReadOnlyList<ItemDevolucaoDto> Itens);
public sealed record DevolucaoConcluidaDto(Guid DevolucaoId, decimal Total, DateTime DevolvidaEmUtc);
public sealed class DevolucaoException(int statusCode, string message) : Exception(message) { public int StatusCode { get; } = statusCode; }
