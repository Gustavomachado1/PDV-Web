using System.Data;
using Microsoft.EntityFrameworkCore;
using PDV.Application;
using PDV.Domain;
using PDV.Infrastructure;

namespace PDV.API.Servicos;

public sealed class DevolucaoService(
    PdvDbContext db, IUsuarioAtual atual, AutorizacaoPermissaoService autorizacao,
    ValeTrocaService valesTroca)
{
    public async Task<MotivosDevolucaoDto> ListarMotivosAsync(CancellationToken ct)
    {
        var uid = atual.UsuarioId ?? throw new DevolucaoException(401, "Sessão inválida.");
        var podeDevolver = await autorizacao.TemPermissaoAsync(uid, "venda.devolver", ct);
        var podeGerenciar = await autorizacao.TemPermissaoAsync(uid, "devolucao.motivos.gerenciar", ct);
        var podeGerenciarPolitica = await autorizacao.TemPermissaoAsync(uid, "devolucao.politica.gerenciar", ct);
        if (!podeDevolver && !podeGerenciar && !podeGerenciarPolitica) throw new DevolucaoException(403, "Sem permissão para consultar motivos de devolução.");
        var motivosQuery = db.MotivosDevolucao.AsNoTracking();
        if (!podeGerenciar) motivosQuery = motivosQuery.Where(x => x.Ativo);
        var motivos = await motivosQuery.OrderBy(x => x.Nome)
            .Select(x => new MotivoDevolucaoDto(x.Id, x.Nome, x.Padrao, x.Ativo)).ToListAsync(ct);
        var politica = await db.PoliticasDevolucao.AsNoTracking().SingleOrDefaultAsync(ct);
        return new MotivosDevolucaoDto(motivos, podeGerenciar, politica?.PrazoDias ?? 30,
            politica?.PermiteForaDoPrazo ?? false, politica?.PermiteAposFechamento ?? false,
            politica?.ValidadeValeTrocaDias ?? 180, politica?.PermiteUsoParcialValeTroca ?? true,
            politica?.LimiteValesTrocaPorVenda ?? 1, podeGerenciarPolitica);
    }

    public async Task<MotivosDevolucaoDto> SalvarPoliticaAsync(AtualizarPoliticaDevolucaoRequest? request, CancellationToken ct)
    {
        var (uid, empresaId) = await ExigirGerenciarPoliticaAsync(ct);
        if (request is null || request.PrazoDias is < 1 or > 365 ||
            request.ValidadeValeTrocaDias is < 1 or > 3650 ||
            request.LimiteValesTrocaPorVenda is < 1 or > 4)
            throw new DevolucaoException(400, "Informe prazos válidos e um limite de 1 a 4 vales-troca por venda.");
        var politica = await db.PoliticasDevolucao.SingleOrDefaultAsync(ct);
        if (politica is null)
        {
            politica = new PoliticaDevolucao { EmpresaId = empresaId };
            db.PoliticasDevolucao.Add(politica);
        }
        politica.PrazoDias = request.PrazoDias;
        politica.PermiteForaDoPrazo = request.PermiteForaDoPrazo;
        politica.PermiteAposFechamento = request.PermiteAposFechamento;
        politica.ValidadeValeTrocaDias = request.ValidadeValeTrocaDias;
        politica.PermiteUsoParcialValeTroca = request.PermiteUsoParcialValeTroca;
        politica.LimiteValesTrocaPorVenda = request.LimiteValesTrocaPorVenda;
        await db.SaveChangesAsync(ct);
        var motivos = await db.MotivosDevolucao.AsNoTracking().OrderBy(x => x.Nome)
            .Select(x => new MotivoDevolucaoDto(x.Id, x.Nome, x.Padrao, x.Ativo)).ToListAsync(ct);
        var podeGerenciarMotivos = await autorizacao.TemPermissaoAsync(uid, "devolucao.motivos.gerenciar", ct);
        return new MotivosDevolucaoDto(motivos, podeGerenciarMotivos, politica.PrazoDias,
            politica.PermiteForaDoPrazo, politica.PermiteAposFechamento,
            politica.ValidadeValeTrocaDias, politica.PermiteUsoParcialValeTroca,
            politica.LimiteValesTrocaPorVenda, true);
    }

    public async Task<MotivoDevolucaoDto> SalvarMotivoAsync(MotivoDevolucaoRequest? request, CancellationToken ct)
    {
        var (uid, empresaId) = await ExigirGerenciarMotivosAsync(ct);
        if (request is null || string.IsNullOrWhiteSpace(request.Nome) || request.Nome.Trim().Length > 100)
            throw new DevolucaoException(400, "Informe um motivo com até 100 caracteres.");
        var nome = request.Nome.Trim();
        if (await db.MotivosDevolucao.AnyAsync(x => x.Nome == nome && x.Id != request.Id, ct))
            throw new DevolucaoException(409, "Já existe um motivo com esse nome.");
        var motivo = request.Id is Guid id ? await db.MotivosDevolucao.SingleOrDefaultAsync(x => x.Id == id, ct) : null;
        if (request.Id is not null && motivo is null) throw new DevolucaoException(404, "Motivo não encontrado.");
        if (motivo?.Padrao == true) throw new DevolucaoException(409, "Motivos padrão não podem ser editados ou inativados.");
        if (motivo is null)
        {
            motivo = new MotivoDevolucao { EmpresaId = empresaId, Padrao = false };
            db.MotivosDevolucao.Add(motivo);
        }
        motivo.Nome = nome; motivo.Ativo = request.Ativo;
        await db.SaveChangesAsync(ct);
        return new MotivoDevolucaoDto(motivo.Id, motivo.Nome, motivo.Padrao, motivo.Ativo);
    }

    public async Task<DevolucaoVendaDto> ObterVendaAsync(Guid vendaId, CancellationToken ct)
    {
        var (uid, empresaId) = await ExigirPermissaoAsync(ct);
        var venda = await db.Vendas.AsNoTracking().SingleOrDefaultAsync(x => x.Id == vendaId &&
            x.Status == StatusVenda.Finalizada, ct) ?? throw new DevolucaoException(404, "Venda finalizada não encontrada.");
        var dataFinalizada = venda.FinalizadaEmUtc ?? throw new DevolucaoException(409, "A venda não tem data de conclusão disponível.");
        var politica = await db.PoliticasDevolucao.AsNoTracking().SingleOrDefaultAsync(ct);
        var foraDoPrazo = dataFinalizada < DateTime.UtcNow.AddDays(-(politica?.PrazoDias ?? 30));
        if (foraDoPrazo && politica?.PermiteForaDoPrazo != true)
            throw new DevolucaoException(409, $"A venda está fora do prazo configurado de {politica?.PrazoDias ?? 30} dias.");
        var operacaoOriginal = await db.OperacoesCaixa.AsNoTracking().SingleOrDefaultAsync(x => x.Id == venda.OperacaoCaixaId, ct)
            ?? throw new DevolucaoException(409, "A operação original da venda não foi encontrada.");
        if (operacaoOriginal.EncerradoEmUtc is not null && politica?.PermiteAposFechamento != true)
            throw new DevolucaoException(409, "A política da empresa não permite devoluções após o fechamento do caixa original.");
        if (!await db.UsuariosFiliais.AnyAsync(x => x.UsuarioId == uid && x.FilialId == venda.FilialId, ct))
            throw new DevolucaoException(404, "Venda não encontrada.");
        var items = await db.ItensVenda.AsNoTracking().Where(x => x.VendaId == venda.Id && !x.Removido).ToListAsync(ct);
        var devolvidos = await db.ItensDevolucoesVendas.AsNoTracking().Where(x => x.EmpresaId == empresaId &&
            items.Select(i => i.Id).Contains(x.ItemVendaId)).GroupBy(x => x.ItemVendaId)
            .ToDictionaryAsync(g => g.Key, g => g.Sum(i => i.Quantidade), ct);
        var podeAutorizarForaDoPrazo = await autorizacao.TemPermissaoAsync(uid, "venda.devolver.fora.prazo", ct);
        return new DevolucaoVendaDto(venda.Id, dataFinalizada, venda.FilialId, operacaoOriginal.Id,
            operacaoOriginal.EncerradoEmUtc is null, politica?.PermiteAposFechamento == true,
            items.Select(i => new ItemDevolucaoDto(i.Id, i.DescricaoProduto, i.UnidadeMedida,
                i.Quantidade, devolvidos.GetValueOrDefault(i.Id), i.PrecoUnitario)).ToArray(), foraDoPrazo, podeAutorizarForaDoPrazo);
    }

    public async Task<HistoricoDevolucoesVendaDto> ListarHistoricoAsync(Guid vendaId, CancellationToken ct)
    {
        var (uid, _) = await ExigirPermissaoAsync(ct);
        var venda = await db.Vendas.AsNoTracking().SingleOrDefaultAsync(x => x.Id == vendaId &&
            x.Status == StatusVenda.Finalizada, ct)
            ?? throw new DevolucaoException(404, "Venda finalizada não encontrada.");
        if (!await db.UsuariosFiliais.AnyAsync(x => x.UsuarioId == uid && x.FilialId == venda.FilialId, ct))
            throw new DevolucaoException(404, "Venda não encontrada.");

        var devolucoes = await db.DevolucoesVendas.AsNoTracking()
            .Where(x => x.VendaId == venda.Id)
            .OrderByDescending(x => x.DevolvidaEmUtc)
            .ToListAsync(ct);
        var ids = devolucoes.Select(x => x.Id).ToArray();
        var itens = await db.ItensDevolucoesVendas.AsNoTracking()
            .Where(x => ids.Contains(x.DevolucaoVendaId)).ToListAsync(ct);
        var pagamentos = await db.PagamentosDevolucoesVendas.AsNoTracking()
            .Where(x => ids.Contains(x.DevolucaoVendaId)).ToListAsync(ct);
        var operacaoIds = devolucoes.Select(x => x.OperacaoCaixaId).Distinct().ToArray();
        var caixas = await (from operacao in db.OperacoesCaixa.AsNoTracking()
                            join caixa in db.Caixas.AsNoTracking() on operacao.CaixaId equals caixa.Id
                            where operacaoIds.Contains(operacao.Id)
                            select new { operacao.Id, caixa.Codigo, caixa.Nome })
            .ToDictionaryAsync(x => x.Id, ct);
        var usuarioIds = devolucoes.Select(x => x.UsuarioId).Distinct().ToArray();
        var usuarios = await db.Usuarios.AsNoTracking().Where(x => usuarioIds.Contains(x.Id))
            .Select(x => new { x.Id, x.Nome }).ToDictionaryAsync(x => x.Id, ct);
        var registros = devolucoes.Select(devolucao =>
        {
            if (!caixas.TryGetValue(devolucao.OperacaoCaixaId, out var caixa))
                throw new DevolucaoException(409, "O caixa vinculado a uma devolução histórica não foi encontrado.");
            usuarios.TryGetValue(devolucao.UsuarioId, out var usuario);
            var itensDevolucao = itens.Where(x => x.DevolucaoVendaId == devolucao.Id)
                .Select(x => new ItemHistoricoDevolucaoDto(x.ProdutoId, x.DescricaoProduto,
                    x.Quantidade, x.PrecoUnitario, x.Subtotal, x.Destino)).ToArray();
            var pagamentosDevolucao = pagamentos.Where(x => x.DevolucaoVendaId == devolucao.Id)
                .Select(x => new PagamentoHistoricoDevolucaoDto(x.Forma, x.Valor)).ToArray();
            return new RegistroHistoricoDevolucaoDto(
                devolucao.Id, devolucao.OperacaoCaixaId, caixa.Codigo, caixa.Nome,
                devolucao.UsuarioId, usuario?.Nome, devolucao.Motivo,
                devolucao.DevolvidaEmUtc, devolucao.ForaDoPrazo,
                devolucao.JustificativaForaDoPrazo, itensDevolucao.Sum(x => x.Subtotal),
                itensDevolucao, pagamentosDevolucao);
        }).ToArray();
        return new HistoricoDevolucoesVendaDto(venda.Id, venda.FilialId, registros);
    }

    public async Task<DevolucaoConcluidaDto> RegistrarAsync(Guid vendaId, RegistrarDevolucaoRequest? request, CancellationToken ct)
    {
        var (uid, empresaId) = await ExigirPermissaoAsync(ct);
        if (request is null || request.MotivoDevolucaoId == Guid.Empty || request.OperacaoCaixaId == Guid.Empty ||
            request.Itens is null || request.Itens.Count == 0 || request.Itens.Any(i => i.Quantidade <= 0 || !Enum.IsDefined(i.Destino)) ||
            !request.ConfirmouEstornoFinanceiro)
            throw new DevolucaoException(400, "Informe motivo, itens, destino de cada item e confirme a regularização financeira.");

        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var venda = await db.Vendas.SingleOrDefaultAsync(x => x.Id == vendaId && x.Status == StatusVenda.Finalizada, ct)
            ?? throw new DevolucaoException(404, "Venda finalizada não encontrada.");
        var dataFinalizada = venda.FinalizadaEmUtc ?? throw new DevolucaoException(409, "A venda não tem data de conclusão disponível.");
        var politica = await db.PoliticasDevolucao.SingleOrDefaultAsync(ct);
        var foraDoPrazo = dataFinalizada < DateTime.UtcNow.AddDays(-(politica?.PrazoDias ?? 30));
        if (foraDoPrazo && politica?.PermiteForaDoPrazo != true)
            throw new DevolucaoException(409, $"A venda está fora do prazo configurado de {politica?.PrazoDias ?? 30} dias.");
        if (foraDoPrazo && (!await autorizacao.TemPermissaoAsync(uid, "venda.devolver.fora.prazo", ct) ||
            string.IsNullOrWhiteSpace(request.JustificativaForaDoPrazo) || request.JustificativaForaDoPrazo.Trim().Length > 500))
            throw new DevolucaoException(403, "A devolução fora do prazo requer autorização específica e justificativa de até 500 caracteres.");
        var operacaoOriginal = await db.OperacoesCaixa.SingleOrDefaultAsync(x => x.Id == venda.OperacaoCaixaId, ct)
            ?? throw new DevolucaoException(409, "A operação original da venda não foi encontrada.");
        if (operacaoOriginal.EncerradoEmUtc is not null && politica?.PermiteAposFechamento != true)
            throw new DevolucaoException(409, "A política da empresa não permite devoluções após o fechamento do caixa original.");
        var operacao = await db.OperacoesCaixa.SingleOrDefaultAsync(x => x.Id == request.OperacaoCaixaId &&
            x.FilialId == venda.FilialId && x.EncerradoEmUtc == null, ct)
            ?? throw new DevolucaoException(409, "Selecione uma operação de caixa aberta da filial da venda.");
        if (operacaoOriginal.EncerradoEmUtc is null && operacao.Id != operacaoOriginal.Id)
            throw new DevolucaoException(409, "Enquanto o caixa original estiver aberto, a devolução deve ser registrada nele.");
        if (!await db.UsuariosFiliais.AnyAsync(x => x.UsuarioId == uid && x.FilialId == venda.FilialId, ct))
            throw new DevolucaoException(404, "Venda não encontrada.");
        var motivoDevolucao = await db.MotivosDevolucao.SingleOrDefaultAsync(x => x.Id == request.MotivoDevolucaoId && x.Ativo, ct)
            ?? throw new DevolucaoException(400, "Selecione um motivo de devolução ativo.");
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
            .GroupBy(x => new { x.Forma, x.ValeTrocaId })
            .Select(g => new { g.Key.Forma, g.Key.ValeTrocaId, Valor = g.Sum(p => p.Valor) }).ToListAsync(ct);
        var devolucoesPagamentoAnteriores = await (from pagamento in db.PagamentosDevolucoesVendas
                                                   join devolucaoAnterior in db.DevolucoesVendas on pagamento.DevolucaoVendaId equals devolucaoAnterior.Id
                                                   where devolucaoAnterior.VendaId == venda.Id
                                                   group pagamento by new { pagamento.Forma, pagamento.ValeTrocaId } into g
                                                   select new { g.Key.Forma, g.Key.ValeTrocaId, Valor = g.Sum(p => p.Valor) })
            .ToListAsync(ct);
        var devolucao = new DevolucaoVenda
        {
            EmpresaId = empresaId, FilialId = venda.FilialId, VendaId = venda.Id,
            OperacaoCaixaId = operacao.Id, UsuarioId = uid, MotivoDevolucaoId = motivoDevolucao.Id, Motivo = motivoDevolucao.Nome,
            EstornoFinanceiroConfirmado = true, DevolvidaEmUtc = DateTime.UtcNow,
            ForaDoPrazo = foraDoPrazo, JustificativaForaDoPrazo = foraDoPrazo ? request.JustificativaForaDoPrazo!.Trim() : null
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
                    Justificativa = $"Devolução {devolucao.Id}: {motivoDevolucao.Nome}",
                    SolicitadoEmUtc = devolucao.DevolvidaEmUtc, ConcluidoEmUtc = devolucao.DevolvidaEmUtc
                });
            }
        }

        if (request.GerarCreditoCliente && request.GerarValeTroca)
            throw new DevolucaoException(400, "Escolha crédito no cadastro do cliente ou vale-troca, não ambos.");

        if (request.GerarCreditoCliente || request.GerarValeTroca)
        {
            if (request.GerarCreditoCliente)
            {
                if (venda.ClienteId is not Guid clienteId)
                    throw new DevolucaoException(400, "Identifique o cliente na venda original para gerar crédito.");
                var cliente = await db.Clientes.SingleOrDefaultAsync(x => x.Id == clienteId && x.Ativo, ct)
                    ?? throw new DevolucaoException(404, "Cliente da venda não encontrado ou está inativo.");
                var saldoAnterior = cliente.SaldoCredito;
                cliente.SaldoCredito = decimal.Round(cliente.SaldoCredito + total, 2, MidpointRounding.AwayFromZero);
                db.MovimentosCreditosClientes.Add(new MovimentoCreditoCliente
                {
                    EmpresaId = empresaId,
                    ClienteId = cliente.Id,
                    DevolucaoVendaId = devolucao.Id,
                    UsuarioId = uid,
                    Tipo = TipoMovimentoCreditoCliente.GeracaoDevolucao,
                    Valor = total,
                    SaldoAnterior = saldoAnterior,
                    SaldoResultante = cliente.SaldoCredito,
                    Justificativa = $"Crédito gerado pela devolução {devolucao.Id}",
                    OcorridoEmUtc = devolucao.DevolvidaEmUtc
                });
            }
            else
            {
                var vale = await valesTroca.EmitirAsync(
                    empresaId, venda.FilialId, venda.ClienteId, devolucao.Id,
                    total, uid, devolucao.DevolvidaEmUtc, ct);
                db.PagamentosDevolucoesVendas.Add(new PagamentoDevolucaoVenda
                {
                    EmpresaId = empresaId,
                    FilialId = venda.FilialId,
                    DevolucaoVendaId = devolucao.Id,
                    Forma = FormaPagamento.ValeTroca,
                    Valor = total,
                    EstornoExternoConfirmado = true,
                    ValeTrocaId = vale.Id
                });
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return new DevolucaoConcluidaDto(
                    devolucao.Id, total, devolucao.DevolvidaEmUtc, vale.Codigo, vale.ValidoAteUtc);
            }
            db.PagamentosDevolucoesVendas.Add(new PagamentoDevolucaoVenda
            {
                EmpresaId = empresaId,
                FilialId = venda.FilialId,
                DevolucaoVendaId = devolucao.Id,
                Forma = FormaPagamento.CreditoCliente,
                Valor = total,
                EstornoExternoConfirmado = true
            });
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return new DevolucaoConcluidaDto(devolucao.Id, total, devolucao.DevolvidaEmUtc);
        }

        var restante = total;
        var dinheiroDevolvido = 0m;
        foreach (var pagamento in pagosOriginais.OrderBy(x => x.Forma))
        {
            var jaDevolvido = devolucoesPagamentoAnteriores
                .Where(x => x.Forma == pagamento.Forma && x.ValeTrocaId == pagamento.ValeTrocaId)
                .Sum(x => x.Valor);
            var disponivel = pagamento.Valor - jaDevolvido;
            var valor = Math.Min(restante, disponivel);
            if (valor <= 0) continue;
            if (pagamento.Forma == FormaPagamento.ValeTroca)
            {
                if (pagamento.ValeTrocaId is not Guid valeTrocaId)
                    throw new DevolucaoException(409, "O vale-troca original não está vinculado ao pagamento.");
                await valesTroca.RestaurarDevolucaoAsync(
                    valeTrocaId, valor, devolucao.Id, venda.Id, uid, devolucao.DevolvidaEmUtc, ct);
            }
            if (operacao.Id == operacaoOriginal.Id)
                db.PagamentosVenda.Add(new PagamentoVenda { EmpresaId = empresaId, FilialId = venda.FilialId,
                    VendaId = venda.Id, Forma = pagamento.Forma, Valor = valor, Estorno = true,
                    ValeTrocaId = pagamento.ValeTrocaId });
            db.PagamentosDevolucoesVendas.Add(new PagamentoDevolucaoVenda { EmpresaId = empresaId,
                FilialId = venda.FilialId, DevolucaoVendaId = devolucao.Id, Forma = pagamento.Forma,
                Valor = valor, EstornoExternoConfirmado = true, ValeTrocaId = pagamento.ValeTrocaId });
            if (pagamento.Forma == FormaPagamento.Dinheiro) dinheiroDevolvido += valor;
            restante -= valor;
        }
        if (restante > 0) throw new DevolucaoException(409, "O valor devolvido excede os pagamentos originais ainda disponíveis.");
        if (dinheiroDevolvido > 0)
        {
            var vendasNoCaixa = await db.Vendas.Where(x => x.OperacaoCaixaId == operacao.Id &&
                    (x.Status == StatusVenda.Finalizada || x.Status == StatusVenda.Cancelada))
                .Select(x => x.Id).ToListAsync(ct);
            var pagamentosNoCaixa = await db.PagamentosVenda.Where(x => vendasNoCaixa.Contains(x.VendaId) && x.Forma == FormaPagamento.Dinheiro)
                .ToListAsync(ct);
            var devolucoesDinheiroEmOutraOperacao = await (from historico in db.DevolucoesVendas
                                                           join vendaHistorica in db.Vendas on historico.VendaId equals vendaHistorica.Id
                                                           join pagamento in db.PagamentosDevolucoesVendas on historico.Id equals pagamento.DevolucaoVendaId
                                                           where historico.OperacaoCaixaId == operacao.Id && vendaHistorica.OperacaoCaixaId != operacao.Id &&
                                                               pagamento.Forma == FormaPagamento.Dinheiro
                                                           select pagamento.Valor).SumAsync(ct);
            var movimentosCaixa = await db.MovimentacoesCaixa.Where(x => x.OperacaoCaixaId == operacao.Id).ToListAsync(ct);
            var dinheiroDisponivel = operacao.ValorInicial + pagamentosNoCaixa.Sum(x => x.Estorno ? -x.Valor : x.Valor) -
                devolucoesDinheiroEmOutraOperacao +
                movimentosCaixa.Where(x => x.Tipo == TipoMovimentacaoCaixa.Suprimento).Sum(x => x.Valor) -
                movimentosCaixa.Where(x => x.Tipo == TipoMovimentacaoCaixa.Sangria).Sum(x => x.Valor);
            if (dinheiroDevolvido > dinheiroDisponivel)
                throw new DevolucaoException(409, "O caixa selecionado não possui dinheiro disponível suficiente para esta devolução.");
        }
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

    private async Task<(Guid UsuarioId, Guid EmpresaId)> ExigirGerenciarMotivosAsync(CancellationToken ct)
    {
        var uid = atual.UsuarioId is Guid id && id != Guid.Empty ? id : throw new DevolucaoException(401, "Sessão inválida.");
        var empresa = atual.EmpresaId is Guid eid && eid != Guid.Empty ? eid : throw new DevolucaoException(401, "Empresa da sessão indisponível.");
        if (!await autorizacao.TemPermissaoAsync(uid, "devolucao.motivos.gerenciar", ct))
            throw new DevolucaoException(403, "Sem permissão para gerenciar motivos de devolução.");
        return (uid, empresa);
    }

    private async Task<(Guid UsuarioId, Guid EmpresaId)> ExigirGerenciarPoliticaAsync(CancellationToken ct)
    {
        var uid = atual.UsuarioId is Guid id && id != Guid.Empty ? id : throw new DevolucaoException(401, "Sessão inválida.");
        var empresa = atual.EmpresaId is Guid eid && eid != Guid.Empty ? eid : throw new DevolucaoException(401, "Empresa da sessão indisponível.");
        if (!await autorizacao.TemPermissaoAsync(uid, "devolucao.politica.gerenciar", ct))
            throw new DevolucaoException(403, "Sem permissão para configurar a política de devoluções.");
        return (uid, empresa);
    }
}

public sealed record ItemDevolucaoSolicitado(Guid ItemVendaId, decimal Quantidade, DestinoItemDevolvido Destino);
public sealed record RegistrarDevolucaoRequest(Guid MotivoDevolucaoId, Guid OperacaoCaixaId,
    IReadOnlyList<ItemDevolucaoSolicitado> Itens, bool ConfirmouEstornoFinanceiro,
    string? JustificativaForaDoPrazo = null, bool GerarCreditoCliente = false,
    bool GerarValeTroca = false);
public sealed record MotivoDevolucaoDto(Guid Id, string Nome, bool Padrao, bool Ativo);
public sealed record MotivosDevolucaoDto(IReadOnlyList<MotivoDevolucaoDto> Motivos, bool PodeGerenciar,
    int PrazoDias, bool PermiteForaDoPrazo, bool PermiteAposFechamento,
    int ValidadeValeTrocaDias, bool PermiteUsoParcialValeTroca,
    int LimiteValesTrocaPorVenda, bool PodeGerenciarPolitica);
public sealed record MotivoDevolucaoRequest(Guid? Id, string Nome, bool Ativo = true);
public sealed record AtualizarPoliticaDevolucaoRequest(
    int PrazoDias, bool PermiteForaDoPrazo, bool PermiteAposFechamento,
    int ValidadeValeTrocaDias = 180, bool PermiteUsoParcialValeTroca = true,
    int LimiteValesTrocaPorVenda = 1);
public sealed record ItemDevolucaoDto(Guid ItemVendaId, string Descricao, string Unidade, decimal Vendida, decimal JaDevolvida, decimal PrecoUnitario);
public sealed record DevolucaoVendaDto(Guid VendaId, DateTime FinalizadaEmUtc, Guid FilialId,
    Guid OperacaoCaixaOriginalId, bool CaixaOriginalAberto, bool PermiteAposFechamento,
    IReadOnlyList<ItemDevolucaoDto> Itens, bool ForaDoPrazo, bool PodeAutorizarForaDoPrazo);
public sealed record DevolucaoConcluidaDto(
    Guid DevolucaoId, decimal Total, DateTime DevolvidaEmUtc,
    string? CodigoValeTroca = null, DateTime? ValeTrocaValidoAteUtc = null);
public sealed record HistoricoDevolucoesVendaDto(
    Guid VendaId, Guid FilialId, IReadOnlyList<RegistroHistoricoDevolucaoDto> Devolucoes);
public sealed record RegistroHistoricoDevolucaoDto(
    Guid DevolucaoId, Guid OperacaoCaixaId, string CaixaCodigo, string CaixaNome,
    Guid UsuarioId, string? UsuarioNome, string Motivo,
    DateTime DevolvidaEmUtc, bool ForaDoPrazo, string? JustificativaForaDoPrazo,
    decimal Total, IReadOnlyList<ItemHistoricoDevolucaoDto> Itens,
    IReadOnlyList<PagamentoHistoricoDevolucaoDto> Pagamentos);
public sealed record ItemHistoricoDevolucaoDto(
    Guid ProdutoId, string Descricao, decimal Quantidade, decimal PrecoUnitario,
    decimal Subtotal, DestinoItemDevolvido Destino);
public sealed record PagamentoHistoricoDevolucaoDto(FormaPagamento Forma, decimal Valor);
public sealed class DevolucaoException(int statusCode, string message) : Exception(message) { public int StatusCode { get; } = statusCode; }
