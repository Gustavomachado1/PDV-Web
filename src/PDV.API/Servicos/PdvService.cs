using Microsoft.EntityFrameworkCore;
using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using PDV.API.Servicos;
using PDV.Application;
using PDV.Domain;
using PDV.Infrastructure;

namespace PDV.API.Servicos;

public sealed class PdvService(
    PdvDbContext db,
    IUsuarioAtual usuarioAtual,
    AutorizacaoPermissaoService autorizacao,
    AutenticacaoService autenticacao,
    ValeTrocaService valesTroca,
    AutorizacaoOfflinePdvService autorizacaoOffline,
    ProvaProdutoOfflinePdvService provaProdutoOffline)
{
    public async Task<IReadOnlyList<OperacaoAbertaPdvDto>> ListarMinhasOperacoesAbertasAsync(CancellationToken ct)
    {
        var usuarioId = await ExigirPermissaoAsync("caixa.consultar", ct);
        var podeCancelar = await autorizacao.TemPermissaoAsync(usuarioId, "venda.cancelar", ct);
        var operacoes = await (from operacao in db.OperacoesCaixa.AsNoTracking()
                      join caixa in db.Caixas.AsNoTracking() on operacao.CaixaId equals caixa.Id
                      join filial in db.Filiais.AsNoTracking() on operacao.FilialId equals filial.Id
                      where operacao.UsuarioAberturaId == usuarioId &&
                            operacao.EncerradoEmUtc == null && caixa.Ativo && filial.Ativa
                      orderby filial.Nome, caixa.Codigo
                      select new OperacaoAbertaPdvDto(
                          operacao.Id, caixa.Id, caixa.Codigo, caixa.Nome,
                          filial.Id, filial.Codigo, filial.Nome, operacao.AbertoEmUtc))
            .ToListAsync(ct);
        return operacoes.Select(x => new OperacaoAbertaPdvDto(x.OperacaoId, x.CaixaId,
            x.CaixaCodigo, x.CaixaNome, x.FilialId, x.FilialCodigo, x.FilialNome,
            x.AbertoEmUtc, podeCancelar)).ToArray();
    }

    public async Task<VendaCanceladaPdvDto> CancelarVendaAsync(
        Guid caixaId, Guid vendaId, CancelarVendaPdvRequest? request, CancellationToken ct)
    {
        var usuarioId = await ExigirPermissaoAsync("venda.cancelar", ct);
        var justificativa = request?.Justificativa?.Trim();
        if (string.IsNullOrWhiteSpace(justificativa) || justificativa.Length > 500)
            throw PdvException.Validacao("Informe uma justificativa de até 500 caracteres para o cancelamento.", "justificativa");
        await using var transacao = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var venda = await db.Vendas.SingleOrDefaultAsync(x => x.Id == vendaId && x.Status != StatusVenda.Cancelada &&
            db.OperacoesCaixa.Any(o => o.Id == x.OperacaoCaixaId && o.CaixaId == caixaId && o.EncerradoEmUtc == null), ct)
            ?? throw PdvException.NaoEncontrado("A venda aberta não foi encontrada para este caixa.");
        if (!await db.UsuariosFiliais.AnyAsync(x => x.UsuarioId == usuarioId && x.FilialId == venda.FilialId, ct))
            throw PdvException.NaoEncontrado("O caixa não está disponível para este usuário.");
        var estornada = venda.Status == StatusVenda.Finalizada;
        if (estornada && await db.DevolucoesVendas.AnyAsync(x => x.VendaId == venda.Id, ct))
            throw PdvException.Conflito("A venda possui devolução registrada e não pode ser cancelada integralmente.");
        if (estornada)
        {
            if (request?.ConfirmouEstornoFinanceiro != true)
                throw PdvException.Validacao("Confirme que realizou a devolução do dinheiro e os estornos externos aplicáveis.", "confirmouEstornoFinanceiro");
            var operacao = await db.OperacoesCaixa.AsNoTracking()
                .SingleAsync(x => x.Id == venda.OperacaoCaixaId, ct);
            if (operacao.EncerradoEmUtc is not null)
                throw PdvException.Conflito("Venda finalizada só pode ser estornada enquanto o caixa original estiver aberto.");
            var pagamentosOriginais = await db.PagamentosVenda
                .Where(x => x.VendaId == venda.Id && !x.Estorno).ToListAsync(ct);
            if (pagamentosOriginais.Count == 0)
                throw PdvException.Conflito("A venda não possui pagamentos registrados para estornar.");
            var creditoUtilizado = pagamentosOriginais
                .Where(x => x.Forma == FormaPagamento.CreditoCliente)
                .Sum(x => x.Valor);
            if (creditoUtilizado > 0)
            {
                if (venda.ClienteId is not Guid clienteId)
                    throw PdvException.Conflito("A venda utilizada com crédito não possui cliente vinculado.");
                var cliente = await db.Clientes.SingleOrDefaultAsync(x => x.Id == clienteId, ct)
                    ?? throw PdvException.Conflito("O cliente vinculado ao crédito não foi encontrado.");
                var saldoAnterior = cliente.SaldoCredito;
                cliente.SaldoCredito = decimal.Round(
                    cliente.SaldoCredito + creditoUtilizado,
                    2,
                    MidpointRounding.AwayFromZero);
                db.MovimentosCreditosClientes.Add(new MovimentoCreditoCliente
                {
                    EmpresaId = venda.EmpresaId,
                    ClienteId = cliente.Id,
                    VendaId = venda.Id,
                    UsuarioId = usuarioId,
                    Tipo = TipoMovimentoCreditoCliente.RestauracaoCancelamento,
                    Valor = creditoUtilizado,
                    SaldoAnterior = saldoAnterior,
                    SaldoResultante = cliente.SaldoCredito,
                    Justificativa = $"Crédito restaurado pelo cancelamento da venda {venda.Id}",
                    OcorridoEmUtc = DateTime.UtcNow
                });
            }
            foreach (var pagamentoVale in pagamentosOriginais.Where(x => x.Forma == FormaPagamento.ValeTroca))
            {
                if (pagamentoVale.ValeTrocaId is not Guid valeTrocaId)
                    throw PdvException.Conflito("O vale-troca utilizado na venda não está vinculado ao pagamento.");
                await valesTroca.RestaurarCancelamentoAsync(
                    valeTrocaId, pagamentoVale.Valor, venda.Id, usuarioId, DateTime.UtcNow, ct);
            }
            var itensEstorno = await db.ItensVenda.Where(x => x.VendaId == venda.Id && !x.Removido).ToListAsync(ct);
            var quantidades = itensEstorno.GroupBy(x => x.ProdutoId)
                .Select(g => new { ProdutoId = g.Key, Quantidade = g.Sum(i => i.Quantidade) }).ToList();
            var saldos = await db.SaldosEstoque.Where(x => x.FilialId == venda.FilialId &&
                quantidades.Select(q => q.ProdutoId).Contains(x.ProdutoId)).ToDictionaryAsync(x => x.ProdutoId, ct);
            foreach (var grupo in quantidades)
                if (!saldos.ContainsKey(grupo.ProdutoId))
                    throw PdvException.Conflito("Configure o saldo de estoque do produto na filial antes de estornar a venda.");

            foreach (var pagamento in pagamentosOriginais)
                db.PagamentosVenda.Add(new PagamentoVenda
                {
                    EmpresaId = venda.EmpresaId, FilialId = venda.FilialId, VendaId = venda.Id,
                    Forma = pagamento.Forma, Valor = pagamento.Valor, Estorno = true,
                    ValeTrocaId = pagamento.ValeTrocaId
                });
            foreach (var grupo in quantidades)
            {
                var saldo = saldos[grupo.ProdutoId];
                var anterior = saldo.Quantidade;
                saldo.Quantidade += grupo.Quantidade;
                db.MovimentosEstoque.Add(new MovimentoEstoque
                {
                    EmpresaId = venda.EmpresaId, FilialId = venda.FilialId, ProdutoId = grupo.ProdutoId,
                    SolicitanteId = usuarioId, Tipo = TipoMovimentoEstoque.EstornoVenda,
                    Situacao = SituacaoMovimentoEstoque.Concluido, Quantidade = grupo.Quantidade,
                    SaldoAnterior = anterior, SaldoResultante = saldo.Quantidade,
                    Justificativa = $"Estorno da venda {venda.Id}: {justificativa}",
                    SolicitadoEmUtc = DateTime.UtcNow, ConcluidoEmUtc = DateTime.UtcNow
                });
            }
        }
        if (!estornada && venda.Status is not (StatusVenda.EmAndamento or StatusVenda.Suspensa))
            throw PdvException.Conflito("A venda não está em um estado que permita cancelamento.");
        venda.Status = StatusVenda.Cancelada;
        venda.CanceladaEmUtc = DateTime.UtcNow;
        venda.CanceladaPorId = usuarioId;
        venda.JustificativaCancelamento = justificativa;
        venda.EstornoFinanceiroConfirmado = estornada;
        await db.SaveChangesAsync(ct);
        await transacao.CommitAsync(ct);
        return new VendaCanceladaPdvDto(venda.Id, venda.Status, venda.CanceladaEmUtc.Value, justificativa, estornada);
    }

    public async Task<IReadOnlyList<ProdutoConsultaPdvDto>> BuscarProdutosAsync(
        Guid caixaId, string? busca, CancellationToken ct)
    {
        var usuarioId = await ExigirPermissaoAsync("caixa.consultar", ct);
        var termo = busca?.Trim();
        if (string.IsNullOrWhiteSpace(termo))
            throw PdvException.Validacao("Informe uma descrição ou código de barras para pesquisar.", "busca");
        if (termo.Length > 100)
            throw PdvException.Validacao("A pesquisa deve ter até 100 caracteres.", "busca");

        var operacao = await db.OperacoesCaixa.AsNoTracking()
            .Where(x => x.CaixaId == caixaId && x.UsuarioAberturaId == usuarioId && x.EncerradoEmUtc == null)
            .Select(x => new { x.FilialId })
            .SingleOrDefaultAsync(ct)
            ?? throw PdvException.Conflito("Abra um caixa vinculado ao seu usuário antes de pesquisar produtos.");

        if (!await db.UsuariosFiliais.AnyAsync(
                x => x.UsuarioId == usuarioId && x.FilialId == operacao.FilialId, ct))
            throw PdvException.NaoEncontrado("O caixa não está disponível para este usuário.");

        var produtos = await db.Produtos.AsNoTracking()
            .Where(x => x.Status == StatusProduto.Ativo &&
                !x.UsoInterno &&
                (x.Descricao.Contains(termo) ||
                 x.CodigosBarras.Any(c => c.Ativo && c.Codigo.Contains(termo))))
            .OrderBy(x => x.Descricao)
            .Take(50)
            .Select(x => new { x.Id, x.Descricao, x.UnidadeMedida, x.Pesavel, x.PrecisaoQuantidade, x.Cortesia })
            .ToListAsync(ct);
        var ids = produtos.Select(x => x.Id).ToArray();
        var precos = await db.CondicoesComerciaisProdutos.AsNoTracking()
            .Where(x => x.FilialId == operacao.FilialId && ids.Contains(x.ProdutoId))
            .ToDictionaryAsync(x => x.ProdutoId, ct);
        var saldos = await db.SaldosEstoque.AsNoTracking()
            .Where(x => x.FilialId == operacao.FilialId && ids.Contains(x.ProdutoId))
            .ToDictionaryAsync(x => x.ProdutoId, ct);

        return produtos.Select(produto =>
        {
            precos.TryGetValue(produto.Id, out var condicao);
            saldos.TryGetValue(produto.Id, out var saldo);
            return new ProdutoConsultaPdvDto(
                produto.Id,
                produto.Descricao,
                produto.UnidadeMedida,
                produto.Pesavel,
                produto.PrecisaoQuantidade,
                produto.Cortesia,
                condicao?.PrecoVenda,
                saldo is not null,
                saldo?.Quantidade ?? 0,
                saldo?.Disponivel ?? false);
        }).ToArray();
    }

    public async Task<CatalogoOfflinePaginaPdvDto> ObterCatalogoOfflinePaginaAsync(
        Guid caixaId, Guid snapshotId, int pagina, int tamanho, CancellationToken ct)
    {
        if (snapshotId == Guid.Empty)
            throw PdvException.Validacao("Informe um identificador válido para o snapshot offline.", "snapshotId");
        if (pagina is < 1 or > 10000)
            throw PdvException.Validacao("A página do catálogo deve estar entre 1 e 10.000.", "pagina");
        if (tamanho is < 1 or > 50)
            throw PdvException.Validacao("O tamanho da página deve estar entre 1 e 50 produtos.", "tamanho");

        var (usuarioId, operacao) = await ObterOperacaoAsync(caixaId, ct);
        var produtos = await db.Produtos.AsNoTracking()
            .Where(x => x.Status == StatusProduto.Ativo && !x.UsoInterno)
            .OrderBy(x => x.Descricao)
            .ThenBy(x => x.Id)
            .Skip((pagina - 1) * tamanho)
            .Take(tamanho + 1)
            .Select(x => new
            {
                x.Id,
                x.Descricao,
                x.UnidadeMedida,
                x.Pesavel,
                x.PrecisaoQuantidade,
                x.Cortesia
            })
            .ToListAsync(ct);

        var temMais = produtos.Count > tamanho;
        if (temMais)
            produtos.RemoveAt(produtos.Count - 1);

        var ids = produtos.Select(x => x.Id).ToArray();
        var precos = await db.CondicoesComerciaisProdutos.AsNoTracking()
            .Where(x => x.FilialId == operacao.FilialId && ids.Contains(x.ProdutoId))
            .ToDictionaryAsync(x => x.ProdutoId, ct);
        var saldos = await db.SaldosEstoque.AsNoTracking()
            .Where(x => x.FilialId == operacao.FilialId && ids.Contains(x.ProdutoId))
            .ToDictionaryAsync(x => x.ProdutoId, ct);

        var itens = produtos.Select(produto =>
        {
            precos.TryGetValue(produto.Id, out var condicao);
            saldos.TryGetValue(produto.Id, out var saldo);
            return new ProdutoConsultaPdvDto(
                produto.Id,
                produto.Descricao,
                produto.UnidadeMedida,
                produto.Pesavel,
                produto.PrecisaoQuantidade,
                produto.Cortesia,
                condicao?.PrecoVenda,
                saldo is not null,
                saldo?.Quantidade ?? 0,
                saldo?.Disponivel ?? false);
        }).ToArray();

        var itensComProva = itens.Select(item => item with
        {
            ConcessaoProdutoOffline = provaProdutoOffline.Emitir(
                operacao.EmpresaId, operacao.FilialId, caixaId, operacao.Id,
                usuarioId, snapshotId, item)
        }).ToArray();

        return new CatalogoOfflinePaginaPdvDto(itensComProva, pagina, temMais, DateTime.UtcNow);
    }

    public async Task<AutorizacaoOfflinePdvDto> EmitirAutorizacaoOfflineAsync(
        Guid caixaId, Guid snapshotId, CancellationToken ct)
    {
        if (snapshotId == Guid.Empty)
            throw PdvException.Validacao("Informe um identificador válido para o snapshot offline.", "snapshotId");
        var (usuarioId, operacao) = await ObterOperacaoAsync(caixaId, ct);
        var caixaAtivo = await db.Caixas.AsNoTracking()
            .AnyAsync(x => x.Id == caixaId && x.Ativo, ct);
        var filialAtiva = await db.Filiais.AsNoTracking()
            .AnyAsync(x => x.Id == operacao.FilialId && x.Ativa, ct);
        if (!caixaAtivo || !filialAtiva)
            throw PdvException.Conflito("O caixa e a filial precisam estar ativos para preparar a operação offline.");

        var regrasPagamento = await db.ConfiguracoesPagamentoFiliais.AsNoTracking()
            .SingleOrDefaultAsync(x => x.FilialId == operacao.FilialId, ct);

        return autorizacaoOffline.Emitir(
            operacao.EmpresaId, operacao.FilialId, caixaId, operacao.Id, usuarioId, snapshotId,
            regrasPagamento?.PermitePagamentoDividido == true,
            regrasPagamento?.ExigeRecebidoDinheiro == true,
            regrasPagamento?.ExigeRecebidoCredito == true,
            regrasPagamento?.ExigeRecebidoDebito == true);
    }

    public async Task<AutorizacaoGerencialOfflinePdvDto> EmitirAutorizacaoGerencialOfflineAsync(
        Guid caixaId, EmitirAutorizacaoGerencialOfflinePdvRequest? request, CancellationToken ct)
    {
        if (request is null || request.AutorizacaoOfflineId == Guid.Empty ||
            request.SnapshotId == Guid.Empty ||
            string.IsNullOrWhiteSpace(request.ConcessaoProtegida) ||
            request.ConcessaoProtegida.Length > 8192 ||
            string.IsNullOrWhiteSpace(request.Login) ||
            string.IsNullOrWhiteSpace(request.Pin) == string.IsNullOrWhiteSpace(request.Senha))
            throw PdvException.Validacao("Informe uma concessão offline válida e o login com PIN ou senha do gerente.");

        var (operadorId, operacao) = await ObterOperacaoAsync(caixaId, ct);
        if (!autorizacaoOffline.TentarValidar(
                request.ConcessaoProtegida, operacao.EmpresaId, operacao.FilialId,
                caixaId, operacao.Id, operadorId, out var concessao) ||
            concessao is null ||
            concessao.Id != request.AutorizacaoOfflineId ||
            concessao.SnapshotId != request.SnapshotId)
            throw PdvException.Conflito("A concessão offline não corresponde à operação e ao snapshot atuais.");

        var autorizador = !string.IsNullOrWhiteSpace(request.Pin)
            ? await autenticacao.AutorizarComPinAsync(
                operacao.EmpresaId, request.Login, request.Pin, ct)
            : await autenticacao.ReautenticarParaAutorizacaoAsync(
                operacao.EmpresaId, request.Login, request.Senha!, ct);
        if (autorizador is null)
            throw PdvException.NaoAutorizado("As credenciais do gerente são inválidas.");
        if (autorizador.Id == operadorId)
            throw PdvException.Proibido("O operador da venda não pode autorizar a própria exceção offline.");
        if (!await db.UsuariosFiliais.AnyAsync(
                x => x.UsuarioId == autorizador.Id && x.FilialId == operacao.FilialId, ct))
            throw PdvException.Proibido("O gerente não está habilitado para a filial desta operação.");
        if (!await autorizacao.TemPermissaoAsync(autorizador.Id, "caixa.fechar", ct))
            throw PdvException.Proibido("O usuário informado não tem permissão para autorizar a exceção offline.");

        var id = Guid.NewGuid();
        var agora = DateTime.UtcNow;
        db.Autorizacoes.Add(new AutorizacaoOperacao
        {
            EmpresaId = operacao.EmpresaId,
            FilialId = operacao.FilialId,
            SolicitanteId = operadorId,
            AutorizadorId = autorizador.Id,
            Operacao = "pdv.offline.limite.excecao",
            Referencia = $"{operacao.Id:N}:{concessao.Id:N}:{id:N}",
            Justificativa = "Uma venda offline adicional limitada a R$ 500.",
            Resultado = ResultadoAutorizacao.Aprovada,
            SolicitadaEmUtc = agora,
            DecididaEmUtc = agora
        });

        var autorizacaoGerencial = autorizacaoOffline.EmitirExcecaoGerencial(
            id, concessao.Id, operacao.EmpresaId, operacao.FilialId, caixaId,
            operacao.Id, operadorId, autorizador.Id, concessao.SnapshotId, concessao.ExpiraEmUtc);
        await db.SaveChangesAsync(ct);
        return autorizacaoGerencial;
    }

    public async Task<VendaOfflineSincronizadaPdvDto> SincronizarVendaOfflineAsync(
        Guid caixaId, VendaOfflineSincronizacaoPdvRequest? request, CancellationToken ct)
        => await SincronizarVendaOfflineInternaAsync(caixaId, request, null, ct);

    public async Task<VendaOfflineSincronizadaPdvDto> ReconciliarVendaOfflineAsync(
        Guid caixaDestinoId, ReconciliarVendaOfflinePdvRequest? request, CancellationToken ct)
    {
        if (request is null || request.OperacaoDestinoId == Guid.Empty ||
            string.IsNullOrWhiteSpace(request.Login) ||
            string.IsNullOrWhiteSpace(request.Pin) == string.IsNullOrWhiteSpace(request.Senha) ||
            string.IsNullOrWhiteSpace(request.Justificativa) ||
            request.Justificativa.Trim().Length > 500)
            throw PdvException.Validacao(
                "Informe a operação de destino, as credenciais de outro gerente e uma justificativa de até 500 caracteres.");

        return await SincronizarVendaOfflineInternaAsync(
            caixaDestinoId,
            request.Venda,
            new ReconciliacaoVendaOffline(
                request.OperacaoDestinoId, request.Login, request.Pin, request.Senha,
                request.Justificativa.Trim()),
            ct);
    }

    private async Task<VendaOfflineSincronizadaPdvDto> SincronizarVendaOfflineInternaAsync(
        Guid caixaRotaId,
        VendaOfflineSincronizacaoPdvRequest? request,
        ReconciliacaoVendaOffline? reconciliacao,
        CancellationToken ct)
    {
        if (request is null || request.Id == Guid.Empty || request.EmpresaId == Guid.Empty ||
            caixaRotaId == Guid.Empty || request.FilialId == Guid.Empty ||
            request.CaixaId == Guid.Empty ||
            request.OperacaoId == Guid.Empty || request.OperadorId == Guid.Empty ||
            request.AutorizacaoOfflineId is not Guid autorizacaoId || autorizacaoId == Guid.Empty ||
            !Guid.TryParse(request.SnapshotId, out var snapshotId) || snapshotId == Guid.Empty ||
            request.Scope != $"filial:{request.FilialId}:caixa:{request.CaixaId}" ||
            request.CriadaEmUtc.Kind != DateTimeKind.Utc ||
            request.Itens is null || request.Itens.Count is < 1 or > 100 ||
            request.Itens.Any(x => x is null) ||
            request.Pagamentos is null || request.Pagamentos.Count is < 1 or > 3 ||
            request.Pagamentos.Any(x => x is null) ||
            request.Total <= 0 || request.Total > 2500m ||
            decimal.Round(request.Total, 2, MidpointRounding.AwayFromZero) != request.Total ||
            string.IsNullOrWhiteSpace(request.ConcessaoProtegida) ||
            request.ConcessaoProtegida.Length > 8192 ||
            (request.AutorizacaoGerencialOfflineId is null) !=
                string.IsNullOrWhiteSpace(request.ConcessaoGerencialOfflineProtegida) ||
            request.ConcessaoGerencialOfflineProtegida?.Length > 8192)
            throw PdvException.Validacao("A venda offline contém dados incompletos ou inválidos.");

        await using var transacao = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;

        var usuarioId = await ExigirPermissaoAsync("caixa.consultar", ct);
        var operacao = await db.OperacoesCaixa
            .SingleOrDefaultAsync(x => x.Id == request.OperacaoId && x.CaixaId == request.CaixaId, ct)
            ?? throw PdvException.NaoEncontrado("A operação de caixa da venda offline não foi encontrada.");
        if (request.EmpresaId != operacao.EmpresaId || request.FilialId != operacao.FilialId ||
            request.OperadorId != operacao.UsuarioAberturaId ||
            (reconciliacao is null && usuarioId != request.OperadorId) ||
            !await db.UsuariosFiliais.AnyAsync(
                x => x.UsuarioId == usuarioId && x.FilialId == operacao.FilialId, ct))
            throw PdvException.NaoEncontrado("A venda offline não pertence a uma operação disponível para este usuário.");

        if (reconciliacao is null && caixaRotaId != request.CaixaId)
            throw PdvException.NaoEncontrado("A venda offline pertence a outro caixa.");

        var operacaoDestino = operacao;
        if (reconciliacao is not null)
        {
            operacaoDestino = await db.OperacoesCaixa
                .SingleOrDefaultAsync(x => x.Id == reconciliacao.OperacaoDestinoId &&
                    x.CaixaId == caixaRotaId, ct)
                ?? throw PdvException.NaoEncontrado("A operação de destino não foi encontrada neste caixa.");
            if (operacaoDestino.EmpresaId != operacao.EmpresaId ||
                operacaoDestino.FilialId != operacao.FilialId ||
                operacaoDestino.UsuarioAberturaId != usuarioId)
                throw PdvException.Proibido(
                    "A reconciliação exige uma operação aberta da mesma filial, iniciada pelo usuário atual.");
            if (!await db.Caixas.AnyAsync(
                    x => x.Id == caixaRotaId && x.FilialId == operacao.FilialId && x.Ativo, ct) ||
                !await db.Filiais.AnyAsync(x => x.Id == operacao.FilialId && x.Ativa, ct))
                throw PdvException.Conflito("O caixa e a filial de destino precisam estar ativos.");
        }

        var payloadHash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(request)));
        var registroIdempotencia = await db.Auditoria.IgnoreQueryFilters()
            .SingleOrDefaultAsync(x => x.Id == request.Id, ct);
        if (registroIdempotencia is not null)
        {
            if (registroIdempotencia.EmpresaId != operacao.EmpresaId ||
                registroIdempotencia.Operacao != "VendaOffline.Sincronizar" ||
                registroIdempotencia.Entidade != "Venda" ||
                registroIdempotencia.EntidadeId != request.Id.ToString("D"))
                throw PdvException.Conflito("O identificador offline já está associado a outro registro.");

            var registro = LerAuditoriaSincronizacao(registroIdempotencia);
            if (registro.HashPayload != payloadHash || registro.OperacaoId != operacao.Id ||
                registro.AutorizacaoOfflineId != autorizacaoId ||
                (registro.OperacaoDestinoId ?? registro.OperacaoId) != operacaoDestino.Id)
                throw PdvException.Conflito("A venda offline já foi sincronizada com outros dados.");

            var respostaRepetida = CriarRespostaSincronizacao(registro);
            if (transacao is not null)
                await transacao.CommitAsync(ct);
            return respostaRepetida;
        }

        if (await db.Vendas.IgnoreQueryFilters().AnyAsync(x => x.Id == request.Id, ct))
            throw PdvException.Conflito("O identificador offline já está associado a outra venda.");

        Guid? autorizadorReconciliacaoId = null;
        if (reconciliacao is null)
        {
            if (operacao.EncerradoEmUtc is not null)
                throw PdvException.Conflito(
                    "A operação original está fechada. Reconcile a venda em uma operação aberta com autorização gerencial.");
        }
        else
        {
            if (operacao.EncerradoEmUtc is null ||
                request.CriadaEmUtc < operacao.AbertoEmUtc ||
                request.CriadaEmUtc > operacao.EncerradoEmUtc.Value)
                throw PdvException.Conflito(
                    "A venda precisa ter ocorrido enquanto a operação original estava aberta.");
            if (operacaoDestino.EncerradoEmUtc is not null)
                throw PdvException.Conflito("A operação de destino precisa estar aberta para reconciliar a venda.");

            var autorizador = !string.IsNullOrWhiteSpace(reconciliacao.Pin)
                ? await autenticacao.AutorizarComPinAsync(
                    operacao.EmpresaId, reconciliacao.Login, reconciliacao.Pin, ct)
                : await autenticacao.ReautenticarParaAutorizacaoAsync(
                    operacao.EmpresaId, reconciliacao.Login, reconciliacao.Senha!, ct);
            if (autorizador is null)
                throw PdvException.NaoAutorizado("As credenciais do gerente são inválidas.");
            if (autorizador.Id == usuarioId || autorizador.Id == request.OperadorId)
                throw PdvException.Proibido(
                    "O operador da reconciliação e o operador da venda não podem autorizá-la.");
            if (!await db.UsuariosFiliais.AnyAsync(
                    x => x.UsuarioId == autorizador.Id && x.FilialId == operacao.FilialId, ct))
                throw PdvException.Proibido("O gerente não está habilitado para a filial desta operação.");
            if (!await autorizacao.TemPermissaoAsync(autorizador.Id, "caixa.fechar", ct))
                throw PdvException.Proibido(
                    "O usuário informado não tem permissão para autorizar a reconciliação offline.");
            autorizadorReconciliacaoId = autorizador.Id;

            var agoraAutorizacao = DateTime.UtcNow;
            db.Autorizacoes.Add(new AutorizacaoOperacao
            {
                EmpresaId = operacao.EmpresaId,
                FilialId = operacao.FilialId,
                SolicitanteId = usuarioId,
                AutorizadorId = autorizador.Id,
                Operacao = "pdv.offline.reconciliar",
                Referencia = $"{request.Id:N}:{operacao.Id:N}:{operacaoDestino.Id:N}",
                Justificativa = reconciliacao.Justificativa,
                Resultado = ResultadoAutorizacao.Aprovada,
                SolicitadaEmUtc = agoraAutorizacao,
                DecididaEmUtc = agoraAutorizacao
            });
        }

        if (!autorizacaoOffline.TentarValidarVenda(
                request.ConcessaoProtegida, operacao.EmpresaId, operacao.FilialId,
                request.CaixaId, operacao.Id, request.OperadorId, snapshotId,
                request.CriadaEmUtc, out var concessao) ||
            concessao is null || concessao.Id != autorizacaoId)
            throw PdvException.Conflito("A concessão offline não autoriza esta venda ou seu horário.");

        var formas = new HashSet<FormaPagamento>();
        foreach (var pagamento in request.Pagamentos)
        {
            if (!Enum.IsDefined(typeof(FormaPagamento), pagamento.Forma) ||
                pagamento.Forma is not (int)FormaPagamento.Dinheiro and
                    not (int)FormaPagamento.Credito and not (int)FormaPagamento.Debito ||
                !concessao.FormasPagamento.Contains((FormaPagamento)pagamento.Forma) ||
                !formas.Add((FormaPagamento)pagamento.Forma) ||
                pagamento.Valor <= 0 || pagamento.Valor > 999999999999m ||
                decimal.Round(pagamento.Valor, 2, MidpointRounding.AwayFromZero) != pagamento.Valor ||
                (pagamento.ValorRecebido is decimal recebido &&
                    (recebido < pagamento.Valor || recebido > 999999999999m ||
                     (pagamento.Forma != (int)FormaPagamento.Dinheiro && recebido != pagamento.Valor))))
                throw PdvException.Validacao("A venda offline contém uma forma ou valor de pagamento inválido.", "pagamentos");

            var exigeRecebido = pagamento.Forma switch
            {
                (int)FormaPagamento.Dinheiro => concessao.ExigeRecebidoDinheiro,
                (int)FormaPagamento.Credito => concessao.ExigeRecebidoCredito,
                (int)FormaPagamento.Debito => concessao.ExigeRecebidoDebito,
                _ => false
            };
            if (exigeRecebido && pagamento.ValorRecebido is null)
                throw PdvException.Validacao("Informe o valor recebido exigido pela configuração da filial.", "pagamentos");
        }

        if (request.Pagamentos.Count > 1 && !concessao.PermitePagamentoDividido)
            throw PdvException.Conflito("O pagamento dividido não estava habilitado quando os dados offline foram preparados.");

        var produtoIds = new HashSet<Guid>();
        var provasProdutos = new List<(VendaOfflineItemPdvRequest Item, ProdutoOfflinePdv Prova)>();
        foreach (var item in request.Itens)
        {
            if (item.ProdutoId == Guid.Empty || !produtoIds.Add(item.ProdutoId) ||
                string.IsNullOrWhiteSpace(item.Descricao) || item.Descricao.Length > 200 ||
                string.IsNullOrWhiteSpace(item.UnidadeMedida) || item.UnidadeMedida.Length > 30 ||
                item.PrecisaoQuantidade is < 0 or > 6 ||
                item.Quantidade <= 0 || item.Quantidade > 999999999999m ||
                item.PrecoUnitario < 0 || item.PrecoUnitario > 999999999999m ||
                item.Subtotal < 0 ||
                decimal.Round(item.PrecoUnitario, 2, MidpointRounding.AwayFromZero) != item.PrecoUnitario ||
                decimal.Round(item.Quantidade, item.Pesavel ? item.PrecisaoQuantidade : 0,
                    MidpointRounding.AwayFromZero) != item.Quantidade ||
                decimal.Round(item.Quantidade * item.PrecoUnitario, 2,
                    MidpointRounding.AwayFromZero) != item.Subtotal ||
                !provaProdutoOffline.TentarValidarVenda(
                    item.ConcessaoProdutoOffline, operacao.EmpresaId, operacao.FilialId,
                    request.CaixaId, operacao.Id, request.OperadorId, snapshotId,
                    request.CriadaEmUtc, out var prova) ||
                prova is null || prova.ProdutoId != item.ProdutoId ||
                prova.Descricao != item.Descricao || prova.UnidadeMedida != item.UnidadeMedida ||
                prova.Pesavel != item.Pesavel || prova.PrecisaoQuantidade != item.PrecisaoQuantidade ||
                prova.Cortesia != item.Cortesia || prova.PrecoVenda != item.PrecoUnitario)
                throw PdvException.Conflito("Um item não corresponde ao catálogo assinado pelo servidor.");

            provasProdutos.Add((item, prova));
        }

        var totalItens = request.Itens.Sum(x => x.Subtotal);
        var totalPagamentos = request.Pagamentos.Sum(x => x.Valor);
        if (totalItens != request.Total || totalPagamentos != request.Total)
            throw PdvException.Validacao("O total deve corresponder aos itens e pagamentos da venda offline.");

        var consumosConcessao = await db.Auditoria.AsNoTracking()
            .Where(x => x.Entidade == "OperacaoCaixa" &&
                x.EntidadeId == operacao.Id.ToString("D") &&
                x.Operacao == "VendaOffline.ConsumirConcessao")
            .ToListAsync(ct);
        var totaisConsumidos = consumosConcessao
            .Select(LerAuditoriaConsumoConcessao)
            .ToArray();
        if (totaisConsumidos.Any(x => x.OperacaoId != operacao.Id ||
            x.AutorizacaoOfflineId == Guid.Empty || x.Total <= 0 ||
            (x.AutorizacaoGerencialOfflineId is Guid autorizacaoGerencialId &&
                autorizacaoGerencialId == Guid.Empty) ||
            (x.AutorizacaoGerencialOfflineId is null) != (x.AutorizadorId is null) ||
            (x.AutorizadorId is Guid autorizadorId && autorizadorId == Guid.Empty)))
            throw new InvalidOperationException("Um registro de consumo offline pertence a outra operação.");
        var excecaoJaConsumida = totaisConsumidos.Any(x => x.AutorizacaoGerencialOfflineId is not null);
        var totalConsumido = totaisConsumidos.Sum(x => x.Total);
        if (totaisConsumidos.Length >= concessao.LimiteVendas + 1 ||
            totalConsumido + request.Total > concessao.LimiteValorTotal + 500m)
            throw PdvException.Conflito("A concessão offline atingiu o limite máximo, incluindo a venda adicional gerencial.");
        var excedeLimiteNormal =
            totaisConsumidos.Length >= concessao.LimiteVendas ||
            totalConsumido + request.Total > concessao.LimiteValorTotal;
        ExcecaoGerencialOfflinePdv? excecaoGerencial = null;
        if (excedeLimiteNormal)
        {
            if (excecaoJaConsumida ||
                request.AutorizacaoGerencialOfflineId is not Guid excecaoId ||
                !autorizacaoOffline.TentarValidarExcecaoGerencial(
                    request.ConcessaoGerencialOfflineProtegida, excecaoId, autorizacaoId,
                    operacao.EmpresaId, operacao.FilialId, request.CaixaId, operacao.Id,
                    request.OperadorId, snapshotId, request.CriadaEmUtc, request.Total,
                    out excecaoGerencial) ||
                excecaoGerencial is null)
                throw PdvException.Conflito(
                    "O limite offline normal foi atingido; uma autorização gerencial válida para uma venda de até R$ 500 é necessária.");
        }
        else if (request.AutorizacaoGerencialOfflineId is not null ||
                 !string.IsNullOrWhiteSpace(request.ConcessaoGerencialOfflineProtegida))
        {
            throw PdvException.Conflito("A autorização gerencial só pode ser consumida por uma venda que exceda os limites normais.");
        }

        var produtosExistentes = await db.Produtos.IgnoreQueryFilters().AsNoTracking()
            .Where(x => x.EmpresaId == operacao.EmpresaId && produtoIds.Contains(x.Id))
            .Select(x => x.Id)
            .ToListAsync(ct);
        if (produtosExistentes.Count != produtoIds.Count)
            throw PdvException.Conflito("Um produto da venda não existe mais nesta empresa.");

        var condicoesAtuais = await db.CondicoesComerciaisProdutos.AsNoTracking()
            .Where(x => x.FilialId == operacao.FilialId && produtoIds.Contains(x.ProdutoId))
            .ToDictionaryAsync(x => x.ProdutoId, ct);
        var saldos = await db.SaldosEstoque
            .Where(x => x.FilialId == operacao.FilialId && produtoIds.Contains(x.ProdutoId))
            .ToDictionaryAsync(x => x.ProdutoId, ct);
        if (saldos.Count != produtoIds.Count)
            throw PdvException.Conflito("Configure o saldo de estoque dos produtos antes de sincronizar a venda.");

        var divergenciasPreco = provasProdutos
            .Where(x => !condicoesAtuais.TryGetValue(x.Item.ProdutoId, out var atual) ||
                atual.PrecoVenda != x.Item.PrecoUnitario)
            .Select(x => new DivergenciaPrecoOfflinePdvDto(
                x.Item.ProdutoId,
                x.Item.PrecoUnitario,
                condicoesAtuais.TryGetValue(x.Item.ProdutoId, out var atual) ? atual.PrecoVenda : null,
                x.Item.Quantidade))
            .ToArray();

        var sincronizadaEmUtc = DateTime.UtcNow;
        var venda = new Venda
        {
            Id = request.Id,
            EmpresaId = operacao.EmpresaId,
            FilialId = operacao.FilialId,
            OperacaoCaixaId = operacaoDestino.Id,
            OperadorId = request.OperadorId,
            Status = StatusVenda.Finalizada,
            IniciadaEmUtc = request.CriadaEmUtc,
            FinalizadaEmUtc = request.CriadaEmUtc
        };
        db.Vendas.Add(venda);

        foreach (var (item, prova) in provasProdutos)
        {
            db.ItensVenda.Add(new ItemVenda
            {
                EmpresaId = operacao.EmpresaId,
                FilialId = operacao.FilialId,
                VendaId = venda.Id,
                ProdutoId = item.ProdutoId,
                DescricaoProduto = prova.Descricao,
                UnidadeMedida = prova.UnidadeMedida,
                Pesavel = prova.Pesavel,
                PrecisaoQuantidade = prova.PrecisaoQuantidade,
                Cortesia = prova.Cortesia,
                Quantidade = item.Quantidade,
                PrecoUnitario = item.PrecoUnitario,
                Subtotal = item.Subtotal,
                CriadoEmUtc = request.CriadaEmUtc
            });
        }

        foreach (var pagamento in request.Pagamentos)
            db.PagamentosVenda.Add(new PagamentoVenda
            {
                EmpresaId = operacao.EmpresaId,
                FilialId = operacao.FilialId,
                VendaId = venda.Id,
                Forma = (FormaPagamento)pagamento.Forma,
                Valor = pagamento.Valor,
                ValorRecebido = pagamento.ValorRecebido,
                CriadoEmUtc = request.CriadaEmUtc
            });

        var estoquesNegativos = new List<EstoqueNegativoOfflinePdvDto>();
        foreach (var grupo in request.Itens.GroupBy(x => x.ProdutoId))
        {
            var saldo = saldos[grupo.Key];
            var quantidade = grupo.Sum(x => x.Quantidade);
            var anterior = saldo.Quantidade;
            saldo.Quantidade -= quantidade;
            if (saldo.Quantidade < 0)
                estoquesNegativos.Add(new EstoqueNegativoOfflinePdvDto(
                    grupo.Key, quantidade, anterior, saldo.Quantidade));

            db.MovimentosEstoque.Add(new MovimentoEstoque
            {
                EmpresaId = operacao.EmpresaId,
                FilialId = operacao.FilialId,
                ProdutoId = grupo.Key,
                SolicitanteId = request.OperadorId,
                Tipo = TipoMovimentoEstoque.SaidaVenda,
                Situacao = SituacaoMovimentoEstoque.Concluido,
                Quantidade = quantidade,
                SaldoAnterior = anterior,
                SaldoResultante = saldo.Quantidade,
                Justificativa = $"Venda offline {venda.Id}; sincronizada em {sincronizadaEmUtc:O}",
                SolicitadoEmUtc = request.CriadaEmUtc,
                ConcluidoEmUtc = sincronizadaEmUtc
            });
        }

        var registroAuditoria = new AuditoriaVendaOfflinePdv(
            request.Id, payloadHash, operacao.Id, autorizacaoId, request.Total,
            request.CriadaEmUtc, sincronizadaEmUtc, divergenciasPreco, estoquesNegativos,
            operacaoDestino.Id, autorizadorReconciliacaoId,
            reconciliacao?.Justificativa);
        db.Auditoria.Add(new RegistroAuditoria
        {
            Id = request.Id,
            EmpresaId = operacao.EmpresaId,
            FilialId = operacao.FilialId,
            UsuarioId = request.OperadorId,
            Operacao = "VendaOffline.Sincronizar",
            Entidade = "Venda",
            EntidadeId = request.Id.ToString("D"),
            ValoresPosteriores = JsonSerializer.Serialize(registroAuditoria),
            OcorridoEmUtc = request.CriadaEmUtc,
            RecebidoEmUtc = sincronizadaEmUtc
        });
        db.Auditoria.Add(new RegistroAuditoria
        {
            EmpresaId = operacao.EmpresaId,
            FilialId = operacao.FilialId,
            UsuarioId = request.OperadorId,
            Operacao = "VendaOffline.ConsumirConcessao",
            Entidade = "OperacaoCaixa",
            EntidadeId = operacao.Id.ToString("D"),
            ValoresPosteriores = JsonSerializer.Serialize(new AuditoriaConsumoConcessaoOfflinePdv(
                request.Id, autorizacaoId, operacao.Id, request.Total, payloadHash,
                excecaoGerencial?.Id, excecaoGerencial?.AutorizadorId)),
            OcorridoEmUtc = request.CriadaEmUtc,
            RecebidoEmUtc = sincronizadaEmUtc
        });

        await db.SaveChangesAsync(ct);
        if (transacao is not null)
            await transacao.CommitAsync(ct);

        return CriarRespostaSincronizacao(registroAuditoria);
    }

    private sealed record ReconciliacaoVendaOffline(
        Guid OperacaoDestinoId, string Login, string? Pin, string? Senha, string Justificativa);

    public async Task<CarrinhoPdvDto> ObterCarrinhoAsync(Guid caixaId, CancellationToken ct)
    {
        var (usuarioId, operacao) = await ObterOperacaoAsync(caixaId, ct);
        var venda = await db.Vendas.AsNoTracking()
            .Where(x => x.OperacaoCaixaId == operacao.Id && x.Status == StatusVenda.EmAndamento)
            .Select(x => new { x.Id, x.IniciadaEmUtc })
            .SingleOrDefaultAsync(ct);
        if (venda is null) return new CarrinhoPdvDto(null, [], 0m);
        var itens = await db.ItensVenda.AsNoTracking().Where(x => x.VendaId == venda.Id)
            .OrderBy(x => x.CriadoEmUtc)
            .Select(x => new ItemCarrinhoPdvDto(x.Id, x.ProdutoId, x.DescricaoProduto,
                x.UnidadeMedida, x.Quantidade, x.PrecoUnitario, x.Subtotal, x.Removido,
                x.Pesavel, x.PrecisaoQuantidade, x.Cortesia))
            .ToListAsync(ct);
        return new CarrinhoPdvDto(venda.Id, itens, itens.Where(x => !x.Removido).Sum(x => x.Subtotal));
    }

    public async Task<CarrinhoPdvDto> AdicionarItemAsync(
        Guid caixaId, AdicionarItemPdvRequest? request, CancellationToken ct)
    {
        if (request is null || request.ProdutoId == Guid.Empty ||
            request.Quantidade <= 0 || request.Quantidade > 999999999999m)
            throw PdvException.Validacao("Informe um produto e uma quantidade positiva válida.", "quantidade");

        var (usuarioId, operacao) = await ObterOperacaoAsync(caixaId, ct);
        var produto = await db.Produtos.AsNoTracking()
            .Where(x => x.Id == request.ProdutoId && x.Status == StatusProduto.Ativo && !x.UsoInterno)
            .Select(x => new { x.Id, x.Descricao, x.UnidadeMedida, x.Pesavel, x.PrecisaoQuantidade, x.Cortesia })
            .SingleOrDefaultAsync(ct)
            ?? throw PdvException.NaoEncontrado("O produto não está disponível para venda.");
        ValidarQuantidade(request.Quantidade, produto.Pesavel, produto.PrecisaoQuantidade);
        var precoBase = await db.CondicoesComerciaisProdutos.AsNoTracking()
            .Where(x => x.FilialId == operacao.FilialId && x.ProdutoId == produto.Id)
            .Select(x => x.PrecoVenda)
            .SingleOrDefaultAsync(ct);
        if (precoBase is null || precoBase < 0 || (precoBase == 0 && !produto.Cortesia))
            throw PdvException.Conflito("O produto precisa ter preço de venda maior que zero nesta filial.");
        decimal precoEfetivo = await CalcularPrecoEfetivoAsync(operacao.FilialId, produto.Id, precoBase.Value, ct);

        var saldo = await db.SaldosEstoque.AsNoTracking()
            .Where(x => x.FilialId == operacao.FilialId && x.ProdutoId == produto.Id)
            .Select(x => new { x.Quantidade, x.Disponivel })
            .SingleOrDefaultAsync(ct);
        if (saldo is null || !saldo.Disponivel)
            throw PdvException.Conflito("O produto não possui estoque disponível configurado nesta filial.");
        if (saldo.Quantidade < request.Quantidade)
        {
            var permiteNegativo = await db.Filiais.AsNoTracking()
                .Where(x => x.Id == operacao.FilialId)
                .Select(x => new { x.EmpresaId, x.PermiteEstoqueNegativo })
                .SingleAsync(ct);
            var permitido = permiteNegativo.PermiteEstoqueNegativo ?? await db.Empresas.AsNoTracking()
                .Where(x => x.Id == permiteNegativo.EmpresaId)
                .Select(x => x.PermiteEstoqueNegativo).SingleAsync(ct);
            if (!permitido || !await autorizacao.TemPermissaoAsync(usuarioId, "estoque.negativo.permitir", ct))
                throw PdvException.Conflito("A quantidade excede o estoque disponível ou não há permissão para estoque negativo.");
        }

        await using var transacao = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var venda = await db.Vendas
            .Where(x => x.OperacaoCaixaId == operacao.Id && x.Status == StatusVenda.EmAndamento)
            .SingleOrDefaultAsync(ct);
        if (venda is null)
        {
            venda = new Venda
            {
                EmpresaId = usuarioAtual.EmpresaId!.Value,
                FilialId = operacao.FilialId,
                OperacaoCaixaId = operacao.Id,
                OperadorId = usuarioId,
                Status = StatusVenda.EmAndamento,
                IniciadaEmUtc = DateTime.UtcNow
            };
            db.Vendas.Add(venda);
        }
        var quantidadeNoCarrinho = await db.ItensVenda.AsNoTracking()
            .Where(x => x.VendaId == venda.Id && x.ProdutoId == produto.Id && !x.Removido)
            .SumAsync(x => (decimal?)x.Quantidade, ct) ?? 0m;
        var saldoAtual = await db.SaldosEstoque.AsNoTracking()
            .Where(x => x.FilialId == operacao.FilialId && x.ProdutoId == produto.Id)
            .Select(x => new { x.Quantidade, x.Disponivel })
            .SingleOrDefaultAsync(ct);
        if (saldoAtual is null || !saldoAtual.Disponivel)
            throw PdvException.Conflito("O produto não possui estoque disponível configurado nesta filial.");
        if (saldoAtual.Quantidade < quantidadeNoCarrinho + request.Quantidade)
        {
            var permiteNegativo = await EstoqueNegativoHabilitadoAsync(operacao.FilialId, ct);
            if (!permiteNegativo || !await autorizacao.TemPermissaoAsync(
                    usuarioId, "estoque.negativo.permitir", ct))
                throw PdvException.Conflito("A quantidade total deste produto excede o estoque disponível.");
        }
        db.ItensVenda.Add(new ItemVenda
        {
            EmpresaId = venda.EmpresaId,
            FilialId = operacao.FilialId,
            VendaId = venda.Id,
            ProdutoId = produto.Id,
            DescricaoProduto = produto.Descricao,
            UnidadeMedida = produto.UnidadeMedida,
            Pesavel = produto.Pesavel,
            PrecisaoQuantidade = produto.PrecisaoQuantidade,
            Cortesia = produto.Cortesia,
            Quantidade = request.Quantidade,
            PrecoUnitario = precoEfetivo,
            Subtotal = decimal.Round(request.Quantidade * precoEfetivo, 2, MidpointRounding.AwayFromZero)
        });
        await db.SaveChangesAsync(ct);
        await transacao.CommitAsync(ct);
        return await ObterCarrinhoAsync(caixaId, ct);
    }

    public async Task<CarrinhoPdvDto> AtualizarQuantidadeAsync(
        Guid caixaId, Guid itemId, AtualizarQuantidadePdvRequest? request, CancellationToken ct)
    {
        if (request is null || request.Quantidade <= 0 || request.Quantidade > 999999999999m)
            throw PdvException.Validacao("Informe uma quantidade positiva válida.", "quantidade");

        var (usuarioId, operacao) = await ObterOperacaoAsync(caixaId, ct);
        await using var transacao = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var item = await db.ItensVenda
            .Where(x => x.Id == itemId && !x.Removido && x.FilialId == operacao.FilialId &&
                db.Vendas.Any(v => v.Id == x.VendaId && v.OperacaoCaixaId == operacao.Id &&
                    v.Status == StatusVenda.EmAndamento && v.OperadorId == usuarioId))
            .SingleOrDefaultAsync(ct)
            ?? throw PdvException.NaoEncontrado("O item não pertence ao carrinho deste caixa.");

        var quantidadeOutrosItens = await db.ItensVenda.AsNoTracking()
            .Where(x => x.VendaId == item.VendaId && x.ProdutoId == item.ProdutoId && x.Id != item.Id)
            .SumAsync(x => (decimal?)x.Quantidade, ct) ?? 0m;
        ValidarQuantidade(request.Quantidade, item.Pesavel, item.PrecisaoQuantidade);
        var quantidadeTotal = quantidadeOutrosItens + request.Quantidade;
        var saldo = await db.SaldosEstoque.AsNoTracking()
            .Where(x => x.FilialId == operacao.FilialId && x.ProdutoId == item.ProdutoId)
            .Select(x => new { x.Quantidade, x.Disponivel })
            .SingleOrDefaultAsync(ct);
        if (saldo is null || !saldo.Disponivel)
            throw PdvException.Conflito("O produto não possui estoque disponível configurado nesta filial.");
        if (saldo.Quantidade < quantidadeTotal)
        {
            var config = await db.Filiais.AsNoTracking().Where(x => x.Id == operacao.FilialId)
                .Select(x => new { x.EmpresaId, x.PermiteEstoqueNegativo }).SingleAsync(ct);
            var permiteNegativo = config.PermiteEstoqueNegativo ?? await db.Empresas.AsNoTracking()
                .Where(x => x.Id == config.EmpresaId).Select(x => x.PermiteEstoqueNegativo).SingleAsync(ct);
            if (!permiteNegativo || !await autorizacao.TemPermissaoAsync(
                    usuarioId, "estoque.negativo.permitir", ct))
                throw PdvException.Conflito("A quantidade excede o estoque disponível ou não há permissão para estoque negativo.");
        }

        item.Quantidade = request.Quantidade;
        item.Subtotal = decimal.Round(item.PrecoUnitario * request.Quantidade, 2, MidpointRounding.AwayFromZero);
        await db.SaveChangesAsync(ct);
        await transacao.CommitAsync(ct);
        return await ObterCarrinhoAsync(caixaId, ct);
    }

    public async Task<CarrinhoPdvDto> RemoverItemAsync(
        Guid caixaId, Guid itemId, RemoverItemPdvRequest? request, CancellationToken ct)
    {
        if (request is null || !request.Confirmado ||
            request.Login?.Length > 100 || request.Senha?.Length > 1024 ||
            request.Pin?.Length > 8 || request.Justificativa?.Length > 500)
            throw PdvException.Validacao("Confirme a remoção e informe credenciais completas do autorizador, se necessário.");

        var (operadorId, operacao) = await ObterOperacaoAsync(caixaId, ct);
        var item = await db.ItensVenda
            .Where(x => x.Id == itemId && !x.Removido && x.FilialId == operacao.FilialId &&
                db.Vendas.Any(v => v.Id == x.VendaId && v.OperacaoCaixaId == operacao.Id &&
                    v.Status == StatusVenda.EmAndamento && v.OperadorId == operadorId))
            .SingleOrDefaultAsync(ct)
            ?? throw PdvException.NaoEncontrado("O item ativo não pertence ao carrinho deste caixa.");

        const string permissao = "venda.item.remover";
        Usuario? aprovador = null;
        if (!await autorizacao.TemPermissaoAsync(operadorId, permissao, ct))
        {
            var empresaId = usuarioAtual.EmpresaId
                ?? throw PdvException.NaoAutenticado("A empresa da sessão não está disponível.");
            if (!string.IsNullOrWhiteSpace(request.Login) && !string.IsNullOrWhiteSpace(request.Pin))
            {
                aprovador = await autenticacao.AutorizarComPinAsync(
                    empresaId, request.Login, request.Pin, ct);
            }
            else
            {
                if (string.IsNullOrWhiteSpace(request.Login) || string.IsNullOrEmpty(request.Senha))
                    throw PdvException.Proibido("Informe login e PIN ou as credenciais de outro usuário com permissão para remover itens.");
                aprovador = await autenticacao.ReautenticarParaAutorizacaoAsync(
                    empresaId, request.Login, request.Senha, ct);
            }
            if (aprovador is null)
                throw PdvException.NaoAutorizado("As credenciais do autorizador são inválidas.");
            if (aprovador.Id == operadorId)
                throw PdvException.Proibido("Quem solicitou a remoção não pode autorizá-la.");
            if (!await db.UsuariosFiliais.AnyAsync(
                    x => x.UsuarioId == aprovador.Id && x.FilialId == operacao.FilialId, ct))
                throw PdvException.Proibido("O autorizador não tem acesso a esta filial.");
            if (!await autorizacao.TemPermissaoAsync(aprovador.Id, permissao, ct))
                throw PdvException.Proibido("O autorizador não possui a permissão específica para remover itens.");
        }

        await using var transacao = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var agora = DateTime.UtcNow;
        item.Removido = true;
        item.RemovidoEmUtc = agora;
        item.RemovidoPorId = operadorId;
        item.AutorizadorId = aprovador?.Id;
        item.JustificativaRemocao = string.IsNullOrWhiteSpace(request.Justificativa)
            ? null : request.Justificativa.Trim();
        if (aprovador is not null)
        {
            var autorizacaoRemocao = new AutorizacaoOperacao
            {
                EmpresaId = usuarioAtual.EmpresaId!.Value,
                FilialId = operacao.FilialId,
                SolicitanteId = operadorId,
                AutorizadorId = aprovador.Id,
                Operacao = permissao,
                Referencia = item.Id.ToString(),
                Justificativa = item.JustificativaRemocao,
                Resultado = ResultadoAutorizacao.Aprovada,
                SolicitadaEmUtc = agora,
                DecididaEmUtc = agora
            };
            db.Autorizacoes.Add(autorizacaoRemocao);
            item.AutorizacaoOperacaoId = autorizacaoRemocao.Id;
        }

        await db.SaveChangesAsync(ct);
        await transacao.CommitAsync(ct);
        return await ObterCarrinhoAsync(caixaId, ct);
    }

    public async Task SuspenderVendaAsync(Guid caixaId, CancellationToken ct)
    {
        var (usuarioId, operacao) = await ObterOperacaoAsync(caixaId, ct);
        if (!await autorizacao.TemPermissaoAsync(usuarioId, "venda.suspender", ct))
            throw PdvException.Proibido("Seu usuário não tem permissão para suspender vendas.");
        var venda = await db.Vendas
            .Where(x => x.OperacaoCaixaId == operacao.Id && x.OperadorId == usuarioId &&
                x.Status == StatusVenda.EmAndamento)
            .SingleOrDefaultAsync(ct)
            ?? throw PdvException.Conflito("Não há venda em andamento para suspender.");
        if (!await db.ItensVenda.AnyAsync(x => x.VendaId == venda.Id && !x.Removido, ct))
            throw PdvException.Conflito("Adicione ao menos um item antes de suspender a venda.");

        venda.Status = StatusVenda.Suspensa;
        venda.SuspensaEmUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    public async Task<FinalizarVendaPdvDto> FinalizarVendaAsync(
        Guid caixaId, FinalizarVendaPdvRequest? request, CancellationToken ct)
    {
        var (usuarioId, operacao) = await ObterOperacaoAsync(caixaId, ct);
        if (request?.Pagamentos is null || request.Pagamentos.Count is < 1 or > 9 ||
            request.Pagamentos.Any(x => x.Valor <= 0 || x.Valor > 999999999999m ||
                (x.ValorRecebido is decimal recebido &&
                    (recebido < x.Valor || (x.Forma != FormaPagamento.Dinheiro && recebido != x.Valor)))))
            throw PdvException.Validacao("Informe de um a nove pagamentos válidos.", "pagamentos");
        if (request.Pagamentos.Where(x => x.Forma != FormaPagamento.ValeTroca)
                .Select(x => x.Forma).Distinct().Count() != request.Pagamentos.Count(x => x.Forma != FormaPagamento.ValeTroca) ||
            request.Pagamentos.Any(x => !Enum.IsDefined(x.Forma)))
            throw PdvException.Validacao("Cada forma de pagamento pode ser informada uma única vez, exceto vales-troca.", "pagamentos");
        var pagamentosValeTroca = request.Pagamentos.Where(x => x.Forma == FormaPagamento.ValeTroca).ToArray();
        if (request.Pagamentos.Any(x => x.Forma == FormaPagamento.ValeTroca
                ? string.IsNullOrWhiteSpace(x.CodigoValeTroca)
                : !string.IsNullOrWhiteSpace(x.CodigoValeTroca)))
            throw PdvException.Validacao("Informe um código de vale-troca somente para pagamentos com vale-troca.", "pagamentos");
        if (pagamentosValeTroca.Select(x => x.CodigoValeTroca?.Trim()).Distinct(StringComparer.Ordinal).Count() != pagamentosValeTroca.Length)
            throw PdvException.Validacao("O mesmo vale-troca não pode ser aplicado mais de uma vez na venda.", "pagamentos");

        await using var transacao = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var venda = request.VendaId is Guid vendaId
            ? await db.Vendas.SingleOrDefaultAsync(x => x.Id == vendaId &&
                x.OperacaoCaixaId == operacao.Id && x.OperadorId == usuarioId, ct)
            : await db.Vendas.Where(x => x.OperacaoCaixaId == operacao.Id &&
                    x.OperadorId == usuarioId && x.Status == StatusVenda.EmAndamento)
                .SingleOrDefaultAsync(ct);
        if (venda is null)
            throw PdvException.Conflito("A venda informada não está disponível neste caixa.");
        if (venda.Status == StatusVenda.Finalizada)
        {
            var repeticao = await ObterFinalizacaoRepetidaAsync(venda, request, ct);
            await transacao.CommitAsync(ct);
            return repeticao;
        }
        if (venda.Status != StatusVenda.EmAndamento)
            throw PdvException.Conflito("A venda não está em andamento para ser finalizada.");
        var itens = await db.ItensVenda.Where(x => x.VendaId == venda.Id && !x.Removido).ToListAsync(ct);
        if (itens.Count == 0) throw PdvException.Conflito("Adicione ao menos um item à venda.");
        foreach (var grupo in itens.GroupBy(x => x.ProdutoId))
        {
            var atual = await db.Produtos.AsNoTracking().Where(x => x.Id == grupo.Key)
                .Select(x => new { x.Status, x.UsoInterno }).SingleOrDefaultAsync(ct);
            var precoBase = await db.CondicoesComerciaisProdutos.AsNoTracking()
                .Where(x => x.FilialId == operacao.FilialId && x.ProdutoId == grupo.Key)
                .Select(x => x.PrecoVenda).SingleOrDefaultAsync(ct);
            if (atual is null || atual.Status != StatusProduto.Ativo || atual.UsoInterno || precoBase is null)
                throw PdvException.Conflito("Produto indisponível ou sem preço configurado.");

            decimal precoEfetivo = await CalcularPrecoEfetivoAsync(operacao.FilialId, grupo.Key, precoBase.Value, ct);
            if (grupo.Any(i => i.PrecoUnitario != precoEfetivo))
                throw PdvException.Conflito("Produto ou preço (com promoção) mudou desde a inclusão. Atualize o carrinho.");
        }
        var total = itens.Sum(x => x.Subtotal);
        if (request.Pagamentos.Sum(x => x.Valor) != total)
            throw PdvException.Validacao("A soma dos pagamentos deve corresponder ao total da venda.", "pagamentos");
        if (request.ClienteId is Guid clienteId && !await db.Clientes.AnyAsync(x => x.Id == clienteId && x.Ativo, ct))
            throw PdvException.Validacao("O cliente selecionado não está disponível nesta empresa.", "clienteId");
        var valorCredito = request.Pagamentos
            .Where(x => x.Forma == FormaPagamento.CreditoCliente)
            .Sum(x => x.Valor);
        if (valorCredito > 0)
        {
            if (request.ClienteId is not Guid clienteCreditoId)
                throw PdvException.Validacao("Identifique o cliente para utilizar crédito.", "clienteId");
            var cliente = await db.Clientes.SingleAsync(x => x.Id == clienteCreditoId, ct);
            if (valorCredito > cliente.SaldoCredito)
                throw PdvException.Conflito("O crédito disponível é insuficiente para esta venda.");
        }
        var politicaVales = await db.PoliticasDevolucao.AsNoTracking().SingleOrDefaultAsync(ct);
        if (pagamentosValeTroca.Length > (politicaVales?.LimiteValesTrocaPorVenda ?? 1))
            throw PdvException.Conflito("A quantidade de vales-troca excede o limite configurado para esta venda.");
        foreach (var pagamentoVale in pagamentosValeTroca)
            await valesTroca.ConsultarAsync(pagamentoVale.CodigoValeTroca, request.ClienteId, ct);
        var config = await db.ConfiguracoesPagamentoFiliais.AsNoTracking()
            .SingleOrDefaultAsync(x => x.FilialId == operacao.FilialId, ct);
        if (request.Pagamentos.Count > 1 && config?.PermitePagamentoDividido != true)
            throw PdvException.Conflito("O pagamento dividido não está habilitado nesta filial.");
        foreach (var pagamento in request.Pagamentos)
        {
            var exige = pagamento.Forma switch
            {
                FormaPagamento.Dinheiro => config?.ExigeRecebidoDinheiro == true,
                FormaPagamento.Pix => config?.ExigeRecebidoPix == true,
                FormaPagamento.Credito => config?.ExigeRecebidoCredito == true,
                FormaPagamento.Debito => config?.ExigeRecebidoDebito == true,
                _ => false
            };
            if (exige && pagamento.ValorRecebido is null)
                throw PdvException.Validacao("Informe o valor recebido exigido pela configuração da filial.", "pagamentos");
        }
        var agrupados = itens.GroupBy(x => x.ProdutoId).Select(g => new { ProdutoId = g.Key, Quantidade = g.Sum(i => i.Quantidade) }).ToList();
        var saldos = await db.SaldosEstoque.Where(x => x.FilialId == operacao.FilialId && agrupados.Select(g => g.ProdutoId).Contains(x.ProdutoId)).ToDictionaryAsync(x => x.ProdutoId, ct);
        var permiteNegativo = await EstoqueNegativoHabilitadoAsync(operacao.FilialId, ct);
        foreach (var grupo in agrupados)
        {
            if (!saldos.TryGetValue(grupo.ProdutoId, out var saldo) || !saldo.Disponivel)
                throw PdvException.Conflito("Um produto não possui estoque disponível configurado nesta filial.");
            if (saldo.Quantidade < grupo.Quantidade && (!permiteNegativo ||
                !await autorizacao.TemPermissaoAsync(usuarioId, "estoque.negativo.permitir", ct)))
                throw PdvException.Conflito("O estoque mudou e não cobre os itens desta venda.");
        }
        var valesUtilizados = new List<ValeTrocaUsoDto>();
        foreach (var pagamento in pagamentosValeTroca)
            valesUtilizados.Add(await valesTroca.UtilizarAsync(
                pagamento.CodigoValeTroca, pagamento.Valor, venda.EmpresaId, request.ClienteId,
                venda.Id, usuarioId, DateTime.UtcNow, ct));
        var idsPorCodigo = pagamentosValeTroca
            .Select((pagamento, indice) => new { Codigo = pagamento.CodigoValeTroca!.Trim(), valesUtilizados[indice].ValeTrocaId })
            .ToDictionary(x => x.Codigo, x => x.ValeTrocaId, StringComparer.Ordinal);
        foreach (var pagamento in request.Pagamentos)
            db.PagamentosVenda.Add(new PagamentoVenda { EmpresaId = venda.EmpresaId, FilialId = venda.FilialId,
                VendaId = venda.Id, Forma = pagamento.Forma, Valor = pagamento.Valor,
                ValorRecebido = pagamento.ValorRecebido,
                ValeTrocaId = pagamento.Forma == FormaPagamento.ValeTroca
                    ? idsPorCodigo[pagamento.CodigoValeTroca!.Trim()]
                    : null });
        foreach (var grupo in agrupados)
        {
            var saldo = saldos[grupo.ProdutoId];
            var anterior = saldo.Quantidade;
            saldo.Quantidade -= grupo.Quantidade;
            db.MovimentosEstoque.Add(new MovimentoEstoque { EmpresaId = venda.EmpresaId, FilialId = venda.FilialId,
                ProdutoId = grupo.ProdutoId, SolicitanteId = usuarioId, Tipo = TipoMovimentoEstoque.SaidaVenda,
                Situacao = SituacaoMovimentoEstoque.Concluido, Quantidade = grupo.Quantidade,
                SaldoAnterior = anterior, SaldoResultante = saldo.Quantidade, Justificativa = $"Venda {venda.Id}",
                SolicitadoEmUtc = DateTime.UtcNow, ConcluidoEmUtc = DateTime.UtcNow });
        }
        if (valorCredito > 0)
        {
            var cliente = await db.Clientes.SingleAsync(x => x.Id == request.ClienteId!.Value, ct);
            var saldoAnterior = cliente.SaldoCredito;
            cliente.SaldoCredito = decimal.Round(cliente.SaldoCredito - valorCredito, 2, MidpointRounding.AwayFromZero);
            db.MovimentosCreditosClientes.Add(new MovimentoCreditoCliente
            {
                EmpresaId = venda.EmpresaId,
                ClienteId = cliente.Id,
                VendaId = venda.Id,
                UsuarioId = usuarioId,
                Tipo = TipoMovimentoCreditoCliente.UtilizacaoVenda,
                Valor = valorCredito,
                SaldoAnterior = saldoAnterior,
                SaldoResultante = cliente.SaldoCredito,
                Justificativa = $"Crédito utilizado na venda {venda.Id}",
                OcorridoEmUtc = DateTime.UtcNow
            });
        }
        var finalizadaEmUtc = DateTime.UtcNow;
        venda.ClienteId = request.ClienteId;
        venda.Status = StatusVenda.Finalizada;
        venda.FinalizadaEmUtc = finalizadaEmUtc;
        await db.SaveChangesAsync(ct);
        await transacao.CommitAsync(ct);
        var troco = request.Pagamentos.Where(x => x.Forma == FormaPagamento.Dinheiro)
            .Sum(x => (x.ValorRecebido ?? x.Valor) - x.Valor);
        return new FinalizarVendaPdvDto(venda.Id, finalizadaEmUtc, total, troco,
            itens.Select(x => new ItemComprovantePdvDto(x.DescricaoProduto, x.UnidadeMedida,
                x.Quantidade, x.PrecoUnitario, x.Subtotal)).ToArray(),
            request.Pagamentos.Select(x => new PagamentoComprovantePdvDto(x.Forma, x.Valor, x.ValorRecebido)).ToArray(),
            valesUtilizados.Where(x => x.CodigoNovoVale is not null)
                .Select(x => new ValeTrocaEmitidoPdvDto(x.CodigoNovoVale!, x.ValeTrocaId)).ToArray());
    }

    private async Task<FinalizarVendaPdvDto> ObterFinalizacaoRepetidaAsync(
        Venda venda, FinalizarVendaPdvRequest request, CancellationToken ct)
    {
        var pagamentosPersistidos = await db.PagamentosVenda.AsNoTracking()
            .Where(x => x.VendaId == venda.Id && !x.Estorno).ToListAsync(ct);
        var idsVales = pagamentosPersistidos.Where(x => x.ValeTrocaId is not null)
            .Select(x => x.ValeTrocaId!.Value).Distinct().ToArray();
        var codigosVales = await db.ValesTroca.AsNoTracking()
            .Where(x => idsVales.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.Codigo, ct);
        var pagamentosRecebidos = pagamentosPersistidos.Select(x =>
            (x.Forma, x.Valor, x.ValorRecebido,
                CodigoValeTroca: x.ValeTrocaId is Guid id ? codigosVales.GetValueOrDefault(id) : null))
            .OrderBy(x => x.Forma).ThenBy(x => x.CodigoValeTroca, StringComparer.Ordinal).ToArray();
        var pagamentosSolicitados = request.Pagamentos.Select(x =>
            (x.Forma, x.Valor, x.ValorRecebido,
                CodigoValeTroca: string.IsNullOrWhiteSpace(x.CodigoValeTroca) ? null : x.CodigoValeTroca.Trim()))
            .OrderBy(x => x.Forma).ThenBy(x => x.CodigoValeTroca, StringComparer.Ordinal).ToArray();
        if (venda.ClienteId != request.ClienteId ||
            !pagamentosRecebidos.SequenceEqual(pagamentosSolicitados))
            throw PdvException.Conflito("A venda já foi finalizada com outros dados de pagamento.");

        var itens = await db.ItensVenda.AsNoTracking()
            .Where(x => x.VendaId == venda.Id && !x.Removido).ToListAsync(ct);
        var finalizadaEmUtc = venda.FinalizadaEmUtc
            ?? throw PdvException.Conflito("A venda finalizada não possui data de conclusão.");
        var valesEmitidosIds = await db.MovimentosValesTroca.AsNoTracking()
            .Where(x => x.VendaId == venda.Id && x.Tipo == TipoMovimentoValeTroca.Emissao)
            .Select(x => x.ValeTrocaId).ToListAsync(ct);
        var valesEmitidos = await db.ValesTroca.AsNoTracking()
            .Where(x => valesEmitidosIds.Contains(x.Id))
            .Select(x => new ValeTrocaEmitidoPdvDto(x.Codigo, x.Id)).ToListAsync(ct);
        var troco = pagamentosPersistidos.Where(x => x.Forma == FormaPagamento.Dinheiro)
            .Sum(x => (x.ValorRecebido ?? x.Valor) - x.Valor);
        return new FinalizarVendaPdvDto(venda.Id, finalizadaEmUtc,
            itens.Sum(x => x.Subtotal), troco,
            itens.Select(x => new ItemComprovantePdvDto(x.DescricaoProduto, x.UnidadeMedida,
                x.Quantidade, x.PrecoUnitario, x.Subtotal)).ToArray(),
            pagamentosPersistidos.Select(x =>
                new PagamentoComprovantePdvDto(x.Forma, x.Valor, x.ValorRecebido)).ToArray(),
            valesEmitidos);
    }

    public async Task<ValeTrocaConsultaDto> ConsultarValeTrocaAsync(
        Guid caixaId, string? codigo, Guid? clienteId, CancellationToken ct)
    {
        await ObterOperacaoAsync(caixaId, ct);
        return await valesTroca.ConsultarAsync(codigo, clienteId, ct);
    }

    public async Task<IReadOnlyList<ValeTrocaConsultaDto>> ListarValesTrocaClienteAsync(
        Guid caixaId, Guid clienteId, CancellationToken ct)
    {
        await ObterOperacaoAsync(caixaId, ct);
        return await valesTroca.ListarPorClienteAsync(clienteId, ct);
    }

    public async Task<IReadOnlyList<VendaSuspensaPdvDto>> ListarVendasSuspensasAsync(
        Guid caixaId, CancellationToken ct)
    {
        var (usuarioId, operacao) = await ObterOperacaoAsync(caixaId, ct);
        if (!await autorizacao.TemPermissaoAsync(usuarioId, "venda.suspensa.consultar", ct))
            throw PdvException.Proibido("Seu usuário não tem permissão para consultar vendas suspensas.");
        var vendas = await db.Vendas.AsNoTracking()
            .Where(x => x.OperacaoCaixaId == operacao.Id && x.OperadorId == usuarioId &&
                x.Status == StatusVenda.Suspensa)
            .OrderBy(x => x.SuspensaEmUtc)
            .Select(x => new { x.Id, x.IniciadaEmUtc, x.SuspensaEmUtc })
            .ToListAsync(ct);
        if (vendas.Count == 0) return [];
        var ids = vendas.Select(x => x.Id).ToArray();
        var itens = await db.ItensVenda.AsNoTracking().Where(x => ids.Contains(x.VendaId))
            .GroupBy(x => x.VendaId)
            .Select(g => new
            {
                VendaId = g.Key,
                Itens = g.Count(x => !x.Removido),
                Total = g.Where(x => !x.Removido).Sum(x => x.Subtotal)
            }).ToDictionaryAsync(x => x.VendaId, ct);
        return vendas.Select(v => new VendaSuspensaPdvDto(v.Id, v.IniciadaEmUtc,
            v.SuspensaEmUtc, itens[v.Id].Itens, itens[v.Id].Total)).ToArray();
    }

    public async Task<IReadOnlyList<VendaRecentePdvDto>> ListarVendasRecentesAsync(Guid caixaId, CancellationToken ct)
    {
        var (usuarioId, operacao) = await ObterOperacaoAsync(caixaId, ct);
        var podeCancelar = await autorizacao.TemPermissaoAsync(usuarioId, "venda.cancelar", ct);
        var vendas = await db.Vendas.AsNoTracking()
            .Where(x => x.OperacaoCaixaId == operacao.Id &&
                (x.Status == StatusVenda.Finalizada || x.Status == StatusVenda.Cancelada))
            .OrderByDescending(x => x.FinalizadaEmUtc ?? x.CanceladaEmUtc ?? x.IniciadaEmUtc)
            .Take(50)
            .Select(x => new { x.Id, x.Status, x.FinalizadaEmUtc, x.CanceladaEmUtc, x.JustificativaCancelamento })
            .ToListAsync(ct);
        if (vendas.Count == 0) return [];
        var ids = vendas.Select(x => x.Id).ToArray();
        var itens = await db.ItensVenda.AsNoTracking().Where(x => ids.Contains(x.VendaId) && !x.Removido)
            .GroupBy(x => x.VendaId).Select(g => new { VendaId = g.Key, Quantidade = g.Sum(x => x.Quantidade) })
            .ToDictionaryAsync(x => x.VendaId, ct);
        var totais = await db.PagamentosVenda.AsNoTracking().Where(x => ids.Contains(x.VendaId) && !x.Estorno)
            .GroupBy(x => x.VendaId).Select(g => new { VendaId = g.Key, Total = g.Sum(x => x.Valor) })
            .ToDictionaryAsync(x => x.VendaId, ct);
        return vendas.Select(x => new VendaRecentePdvDto(x.Id, x.Status,
            x.FinalizadaEmUtc ?? x.CanceladaEmUtc, totais.GetValueOrDefault(x.Id)?.Total ?? 0m,
            itens.GetValueOrDefault(x.Id)?.Quantidade ?? 0m,
            x.Status == StatusVenda.Finalizada && podeCancelar, x.JustificativaCancelamento)).ToArray();
    }

    public async Task<CarrinhoPdvDto> RetomarVendaAsync(
        Guid caixaId, Guid vendaId, RetomarVendaPdvRequest? request, CancellationToken ct)
    {
        if (request?.Login?.Length > 100 || request?.Senha?.Length > 1024 ||
            request?.Pin?.Length > 8)
            throw PdvException.Validacao("Informe login e senha completos do autorizador.");
        var (usuarioId, operacao) = await ObterOperacaoAsync(caixaId, ct);
        if (!await autorizacao.TemPermissaoAsync(usuarioId, "venda.retomar", ct))
            throw PdvException.Proibido("Seu usuário não tem permissão para retomar vendas.");
        await using var transacao = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var venda = await db.Vendas
            .Where(x => x.Id == vendaId && x.OperacaoCaixaId == operacao.Id &&
                x.OperadorId == usuarioId && x.Status == StatusVenda.Suspensa)
            .SingleOrDefaultAsync(ct)
            ?? throw PdvException.NaoEncontrado("A venda suspensa não foi encontrada para este operador e caixa.");
        if (await db.Vendas.AnyAsync(x => x.OperacaoCaixaId == operacao.Id &&
                x.Status == StatusVenda.EmAndamento, ct))
            throw PdvException.Conflito("Suspenda ou conclua o carrinho atual antes de retomar outra venda.");

        var itens = await db.ItensVenda.AsNoTracking()
            .Where(x => x.VendaId == venda.Id && !x.Removido)
            .Select(x => new { x.ProdutoId, x.Quantidade })
            .ToListAsync(ct);
        var saldos = await db.SaldosEstoque.AsNoTracking()
            .Where(x => x.FilialId == operacao.FilialId && itens.Select(i => i.ProdutoId).Contains(x.ProdutoId))
            .ToDictionaryAsync(x => x.ProdutoId, ct);
        var estoqueNegativoHabilitado = await EstoqueNegativoHabilitadoAsync(operacao.FilialId, ct);
        var gruposInsuficientes = new List<(Guid ProdutoId, decimal Quantidade)>();
        foreach (var grupo in itens.GroupBy(x => x.ProdutoId))
        {
            if (!saldos.TryGetValue(grupo.Key, out var saldo) || !saldo.Disponivel)
                throw PdvException.Conflito("A venda não pode ser retomada: há produto sem estoque disponível configurado.");
            if (saldo.Quantidade < grupo.Sum(x => x.Quantidade))
            {
                if (!estoqueNegativoHabilitado)
                    throw PdvException.Conflito("A venda não pode ser retomada: o estoque mudou e a filial não permite estoque negativo.");
                gruposInsuficientes.Add((grupo.Key, grupo.Sum(x => x.Quantidade)));
            }
        }

        if (gruposInsuficientes.Count > 0 &&
            !await autorizacao.TemPermissaoAsync(usuarioId, "estoque.negativo.permitir", ct))
        {
            var empresaId = usuarioAtual.EmpresaId
                ?? throw PdvException.NaoAutenticado("A empresa da sessão não está disponível.");
            Usuario? aprovador = null;
            if (!string.IsNullOrWhiteSpace(request?.Login) && !string.IsNullOrWhiteSpace(request.Pin))
                aprovador = await autenticacao.AutorizarComPinAsync(
                    empresaId, request.Login, request.Pin, ct);
            else
            {
                if (string.IsNullOrWhiteSpace(request?.Login) || string.IsNullOrEmpty(request.Senha))
                    throw PdvException.Proibido("A venda excede o estoque. Informe login e PIN ou as credenciais de outro usuário autorizado.");
                aprovador = await autenticacao.ReautenticarParaAutorizacaoAsync(
                    empresaId, request.Login, request.Senha, ct);
            }
            if (aprovador is null)
                throw PdvException.NaoAutorizado("As credenciais do autorizador são inválidas.");
            if (aprovador.Id == usuarioId)
                throw PdvException.Proibido("Quem solicitou a retomada não pode autorizá-la.");
            if (!await db.UsuariosFiliais.AnyAsync(
                    x => x.UsuarioId == aprovador.Id && x.FilialId == operacao.FilialId, ct))
                throw PdvException.Proibido("O autorizador não tem acesso a esta filial.");
            if (!await autorizacao.TemPermissaoAsync(aprovador.Id, "estoque.negativo.permitir", ct))
                throw PdvException.Proibido("O autorizador não possui a permissão de estoque negativo.");

            var agora = DateTime.UtcNow;
            foreach (var grupo in gruposInsuficientes)
            {
                db.Autorizacoes.Add(new AutorizacaoOperacao
                {
                    EmpresaId = empresaId,
                    FilialId = operacao.FilialId,
                    SolicitanteId = usuarioId,
                    AutorizadorId = aprovador.Id,
                    Operacao = "estoque.negativo.permitir",
                    Referencia = $"venda:{venda.Id};produto:{grupo.ProdutoId};quantidade:{grupo.Quantidade}",
                    Resultado = ResultadoAutorizacao.Aprovada,
                    SolicitadaEmUtc = agora,
                    DecididaEmUtc = agora
                });
            }
        }

        venda.Status = StatusVenda.EmAndamento;
        venda.SuspensaEmUtc = null;
        await db.SaveChangesAsync(ct);
        await transacao.CommitAsync(ct);
        return await ObterCarrinhoAsync(caixaId, ct);
    }

    private async Task<bool> EstoqueNegativoHabilitadoAsync(Guid filialId, CancellationToken ct)
    {
        var filial = await db.Filiais.AsNoTracking().Where(x => x.Id == filialId)
            .Select(x => new { x.EmpresaId, x.PermiteEstoqueNegativo }).SingleAsync(ct);
        return filial.PermiteEstoqueNegativo ?? await db.Empresas.AsNoTracking()
            .Where(x => x.Id == filial.EmpresaId).Select(x => x.PermiteEstoqueNegativo).SingleAsync(ct);
    }

    private async Task<decimal> CalcularPrecoEfetivoAsync(Guid filialId, Guid produtoId, decimal precoBase, CancellationToken ct)
    {
        var agora = DateTime.UtcNow;
        var empresaId = usuarioAtual.EmpresaId ?? Guid.Empty;
        if (empresaId == Guid.Empty) return precoBase;

        var promocoes = await db.Promocoes.AsNoTracking()
            .Include(x => x.Produtos)
            .Include(x => x.Categorias)
            .Where(x => x.EmpresaId == empresaId &&
                        x.Ativa &&
                        x.DataInicioUtc <= agora &&
                        x.DataFimUtc >= agora &&
                        (x.FilialId == null || x.FilialId == filialId))
            .ToListAsync(ct);

        if (promocoes.Count == 0) return precoBase;

        var produtoInfo = await db.Produtos.AsNoTracking()
            .Where(x => x.Id == produtoId)
            .Select(x => new { x.SubcategoriaId })
            .SingleOrDefaultAsync(ct);

        Guid? categoriaId = null;
        if (produtoInfo is not null)
        {
            categoriaId = await db.Subcategorias.AsNoTracking()
                .Where(x => x.Id == produtoInfo.SubcategoriaId)
                .Select(x => (Guid?)x.CategoriaId)
                .SingleOrDefaultAsync(ct);
        }

        decimal melhorPreco = precoBase;
        bool encontrouPromocao = false;

        foreach (var p in promocoes)
        {
            bool aplicavel = false;
            bool temVinculos = p.Produtos.Count > 0 || p.Categorias.Count > 0;

            if (!temVinculos)
            {
                aplicavel = true;
            }
            else
            {
                if (p.Produtos.Any(x => x.ProdutoId == produtoId))
                    aplicavel = true;
                if (categoriaId is Guid catId && p.Categorias.Any(x => x.CategoriaId == catId))
                    aplicavel = true;
            }

            if (aplicavel)
            {
                decimal precoCalculado = p.TipoDesconto == TipoDescontoPromocao.Percentual
                    ? decimal.Round(precoBase * (1m - p.ValorDesconto / 100m), 2, MidpointRounding.AwayFromZero)
                    : decimal.Round(precoBase - p.ValorDesconto, 2, MidpointRounding.AwayFromZero);

                if (precoCalculado < 0) precoCalculado = 0m;

                if (!encontrouPromocao || precoCalculado < melhorPreco)
                {
                    melhorPreco = precoCalculado;
                    encontrouPromocao = true;
                }
            }
        }

        return melhorPreco;
    }

    private async Task<(Guid UsuarioId, OperacaoCaixa Operacao)> ObterOperacaoAsync(Guid caixaId, CancellationToken ct)
    {
        var usuarioId = await ExigirPermissaoAsync("caixa.consultar", ct);
        var operacao = await db.OperacoesCaixa
            .Where(x => x.CaixaId == caixaId && x.UsuarioAberturaId == usuarioId && x.EncerradoEmUtc == null)
            .SingleOrDefaultAsync(ct)
            ?? throw PdvException.Conflito("Abra um caixa vinculado ao seu usuário antes de operar o PDV.");
        if (!await db.UsuariosFiliais.AnyAsync(x => x.UsuarioId == usuarioId && x.FilialId == operacao.FilialId, ct))
            throw PdvException.NaoEncontrado("O caixa não está disponível para este usuário.");
        return (usuarioId, operacao);
    }

    private static AuditoriaVendaOfflinePdv LerAuditoriaSincronizacao(RegistroAuditoria registro)
    {
        try
        {
            return JsonSerializer.Deserialize<AuditoriaVendaOfflinePdv>(registro.ValoresPosteriores ?? "")
                ?? throw new InvalidOperationException("O registro de idempotência da venda offline está incompleto.");
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException("O registro de idempotência da venda offline está inválido.", ex);
        }
    }

    private static AuditoriaConsumoConcessaoOfflinePdv LerAuditoriaConsumoConcessao(
        RegistroAuditoria registro)
    {
        try
        {
            return JsonSerializer.Deserialize<AuditoriaConsumoConcessaoOfflinePdv>(
                    registro.ValoresPosteriores ?? "")
                ?? throw new InvalidOperationException("O registro de consumo da concessão offline está incompleto.");
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException("O registro de consumo da concessão offline está inválido.", ex);
        }
    }

    private static VendaOfflineSincronizadaPdvDto CriarRespostaSincronizacao(
        AuditoriaVendaOfflinePdv registro)
        => new(registro.VendaId, registro.SincronizadaEmUtc, registro.Total,
            registro.DivergenciasPreco, registro.EstoquesNegativos);

    private async Task<Guid> ExigirPermissaoAsync(string codigo, CancellationToken ct)
    {
        var usuarioId = usuarioAtual.UsuarioId is Guid id && id != Guid.Empty
            ? id
            : throw PdvException.NaoAutenticado("A sessão do usuário não está disponível.");
        if (usuarioAtual.EmpresaId is not Guid empresaId || empresaId == Guid.Empty)
            throw PdvException.NaoAutenticado("A empresa da sessão não está disponível.");
        if (!await autorizacao.TemPermissaoAsync(usuarioId, codigo, ct))
            throw PdvException.Proibido("Seu usuário não tem permissão para esta operação.");
        return usuarioId;
    }

    private static void ValidarQuantidade(decimal quantidade, bool pesavel, int precisao)
    {
        if (precisao is < 0 or > 6 || (!pesavel && quantidade != decimal.Truncate(quantidade)) ||
            (pesavel && decimal.Round(quantidade, precisao) != quantidade))
            throw PdvException.Validacao(pesavel
                ? $"A quantidade aceita no máximo {precisao} casas decimais."
                : "Este produto aceita somente quantidades inteiras.", "quantidade");
    }
}

public sealed record OperacaoAbertaPdvDto(
    Guid OperacaoId, Guid CaixaId, string CaixaCodigo, string CaixaNome,
    Guid FilialId, string FilialCodigo, string FilialNome, DateTime AbertoEmUtc, bool PodeCancelar = false);
public sealed record ProdutoConsultaPdvDto(
    Guid ProdutoId, string Descricao, string UnidadeMedida,
    bool Pesavel, int PrecisaoQuantidade, bool Cortesia,
    decimal? PrecoVenda, bool EstoqueConfigurado, decimal QuantidadeEstoque, bool Disponivel,
    string? ConcessaoProdutoOffline = null);
public sealed record CatalogoOfflinePaginaPdvDto(
    IReadOnlyList<ProdutoConsultaPdvDto> Produtos, int Pagina, bool TemMais, DateTime GeradoEmUtc);
public sealed record EmitirAutorizacaoOfflinePdvRequest(Guid SnapshotId);
public sealed record EmitirAutorizacaoGerencialOfflinePdvRequest(
    Guid AutorizacaoOfflineId,
    Guid SnapshotId,
    string ConcessaoProtegida,
    string Login,
    string? Pin,
    string? Senha);
public sealed record AdicionarItemPdvRequest(Guid ProdutoId, decimal Quantidade = 1m);
public sealed record AtualizarQuantidadePdvRequest(decimal Quantidade);
public sealed record CarrinhoPdvDto(Guid? VendaId, IReadOnlyList<ItemCarrinhoPdvDto> Itens, decimal Total);
public sealed record ItemCarrinhoPdvDto(Guid ItemId, Guid ProdutoId, string Descricao,
    string UnidadeMedida, decimal Quantidade, decimal PrecoUnitario, decimal Subtotal, bool Removido,
    bool Pesavel, int PrecisaoQuantidade, bool Cortesia);
public sealed record RemoverItemPdvRequest(
    bool Confirmado, string? Login, string? Senha, string? Justificativa, string? Pin = null);
public sealed record VendaSuspensaPdvDto(
    Guid VendaId, DateTime IniciadaEmUtc, DateTime? SuspensaEmUtc, int QuantidadeItens, decimal Total);
public sealed record VendaRecentePdvDto(Guid VendaId, StatusVenda Status, DateTime? OperadaEmUtc,
    decimal Total, decimal QuantidadeItens, bool PodeCancelar, string? JustificativaCancelamento);
public sealed record RetomarVendaPdvRequest(string? Login, string? Senha, string? Pin = null);
public sealed record CancelarVendaPdvRequest(string? Justificativa, bool ConfirmouEstornoFinanceiro = false);
public sealed record VendaCanceladaPdvDto(Guid VendaId, StatusVenda Status, DateTime CanceladaEmUtc,
    string Justificativa, bool Estornada = false);
public sealed record PagamentoPdvRequest(
    FormaPagamento Forma, decimal Valor, decimal? ValorRecebido, string? CodigoValeTroca = null);
public sealed record FinalizarVendaPdvRequest(
    IReadOnlyList<PagamentoPdvRequest> Pagamentos, Guid? ClienteId = null, Guid? VendaId = null);
public sealed record ItemComprovantePdvDto(string Descricao, string UnidadeMedida,
    decimal Quantidade, decimal PrecoUnitario, decimal Subtotal);
public sealed record PagamentoComprovantePdvDto(FormaPagamento Forma, decimal Valor, decimal? ValorRecebido);
public sealed record ValeTrocaEmitidoPdvDto(string Codigo, Guid ValeTrocaId);
public sealed record FinalizarVendaPdvDto(Guid VendaId, DateTime FinalizadaEmUtc, decimal Total, decimal Troco,
    IReadOnlyList<ItemComprovantePdvDto> Itens, IReadOnlyList<PagamentoComprovantePdvDto> Pagamentos,
    IReadOnlyList<ValeTrocaEmitidoPdvDto> ValesTrocaEmitidos);
public sealed record VendaOfflineSincronizacaoPdvRequest(
    Guid Id,
    string Scope,
    string SnapshotId,
    Guid EmpresaId,
    Guid FilialId,
    Guid CaixaId,
    Guid OperacaoId,
    Guid OperadorId,
    DateTime CriadaEmUtc,
    IReadOnlyList<VendaOfflineItemPdvRequest> Itens,
    IReadOnlyList<VendaOfflinePagamentoPdvRequest> Pagamentos,
    decimal Total,
    Guid? AutorizacaoOfflineId,
    string? ConcessaoProtegida,
    Guid? AutorizacaoGerencialOfflineId = null,
    string? ConcessaoGerencialOfflineProtegida = null);
public sealed record ReconciliarVendaOfflinePdvRequest(
    VendaOfflineSincronizacaoPdvRequest Venda,
    Guid OperacaoDestinoId,
    string Login,
    string? Pin,
    string? Senha,
    string Justificativa);
public sealed record VendaOfflineItemPdvRequest(
    Guid ProdutoId,
    string Descricao,
    string UnidadeMedida,
    bool Pesavel,
    int PrecisaoQuantidade,
    bool Cortesia,
    decimal Quantidade,
    decimal PrecoUnitario,
    decimal Subtotal,
    string? ConcessaoProdutoOffline);
public sealed record VendaOfflinePagamentoPdvRequest(int Forma, decimal Valor, decimal? ValorRecebido);
public sealed record VendaOfflineSincronizadaPdvDto(
    Guid VendaId,
    DateTime SincronizadaEmUtc,
    decimal Total,
    IReadOnlyList<DivergenciaPrecoOfflinePdvDto> DivergenciasPreco,
    IReadOnlyList<EstoqueNegativoOfflinePdvDto> EstoquesNegativos);
public sealed record DivergenciaPrecoOfflinePdvDto(
    Guid ProdutoId, decimal PrecoOffline, decimal? PrecoAtual, decimal Quantidade);
public sealed record EstoqueNegativoOfflinePdvDto(
    Guid ProdutoId, decimal QuantidadeVendida, decimal SaldoAnterior, decimal SaldoResultante);
internal sealed record AuditoriaVendaOfflinePdv(
    Guid VendaId,
    string HashPayload,
    Guid OperacaoId,
    Guid AutorizacaoOfflineId,
    decimal Total,
    DateTime OcorridaEmUtc,
    DateTime SincronizadaEmUtc,
    IReadOnlyList<DivergenciaPrecoOfflinePdvDto> DivergenciasPreco,
    IReadOnlyList<EstoqueNegativoOfflinePdvDto> EstoquesNegativos,
    Guid? OperacaoDestinoId = null,
    Guid? AutorizadorReconciliacaoId = null,
    string? JustificativaReconciliacao = null);
internal sealed record AuditoriaConsumoConcessaoOfflinePdv(
    Guid VendaId,
    Guid AutorizacaoOfflineId,
    Guid OperacaoId,
    decimal Total,
    string HashPayload,
    Guid? AutorizacaoGerencialOfflineId = null,
    Guid? AutorizadorId = null);

public sealed class PdvException(int statusCode, string mensagem, string campo = "pdv") : Exception(mensagem)
{
    public int StatusCode { get; } = statusCode;
    public string Campo { get; } = campo;
    public static PdvException Validacao(string mensagem, string campo = "pdv") => new(400, mensagem, campo);
    public static PdvException NaoAutenticado(string mensagem) => new(401, mensagem);
    public static PdvException Proibido(string mensagem) => new(403, mensagem);
    public static PdvException NaoAutorizado(string mensagem) => new(401, mensagem);
    public static PdvException NaoEncontrado(string mensagem) => new(404, mensagem);
    public static PdvException Conflito(string mensagem) => new(409, mensagem);
}
