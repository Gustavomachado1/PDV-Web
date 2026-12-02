using System.Data;
using Microsoft.EntityFrameworkCore;
using PDV.Application;
using PDV.Domain;
using PDV.Infrastructure;

namespace PDV.API.Servicos;

public sealed class CaixaService(
    PdvDbContext db,
    IUsuarioAtual usuarioAtual,
    AutorizacaoPermissaoService autorizacao,
    TimeProvider timeProvider)
{
    public async Task<IReadOnlyList<FilialCaixaDto>> ListarFiliaisAsync(CancellationToken ct)
    {
        var usuarioId = await ExigirPermissaoAsync("caixa.consultar", ct);
        var empresaId = ExigirEmpresa();
        var filiais = await db.UsuariosFiliais.AsNoTracking()
            .Where(x => x.UsuarioId == usuarioId && x.EmpresaId == empresaId)
            .Join(db.Filiais.AsNoTracking().Where(x => x.Ativa),
                vinculo => vinculo.FilialId,
                filial => filial.Id,
                (_, filial) => new { filial.Id, filial.Codigo, filial.Nome })
            .OrderBy(x => x.Nome)
            .ToListAsync(ct);
        var podeAbrir = await autorizacao.TemPermissaoAsync(usuarioId, "caixa.abrir", ct);
        var podeConfigurar = await autorizacao.TemPermissaoAsync(usuarioId, "caixa.configurar", ct);
        return filiais.Select(x => new FilialCaixaDto(
            x.Id, x.Codigo, x.Nome, podeAbrir, podeConfigurar)).ToArray();
    }

    public async Task<IReadOnlyList<CaixaResumoDto>> ListarAsync(Guid filialId, CancellationToken ct)
    {
        var usuarioId = await ExigirAcessoAsync(filialId, "caixa.consultar", ct);
        var podeAbrir = await autorizacao.TemPermissaoAsync(usuarioId, "caixa.abrir", ct);
        var podeConfigurar = await autorizacao.TemPermissaoAsync(usuarioId, "caixa.configurar", ct);
        var podeFechar = await autorizacao.TemPermissaoAsync(usuarioId, "caixa.fechar", ct);
        var podeMovimentar = await autorizacao.TemPermissaoAsync(usuarioId, "caixa.movimentar", ct);
        var caixas = await db.Caixas.AsNoTracking()
            .Where(x => x.FilialId == filialId && x.Ativo)
            .OrderBy(x => x.Codigo)
            .Select(x => new { x.Id, x.Codigo, x.Nome })
            .ToListAsync(ct);
        var ids = caixas.Select(x => x.Id).ToArray();
        var operacoes = await db.OperacoesCaixa.AsNoTracking()
            .Where(x => x.FilialId == filialId && ids.Contains(x.CaixaId) && x.EncerradoEmUtc == null)
            .Select(x => new { x.Id, x.CaixaId, x.UsuarioAberturaId, x.AbertoEmUtc, x.ValorInicial })
            .ToListAsync(ct);
        var operadores = await NomesUsuariosAsync(operacoes.Select(x => x.UsuarioAberturaId), ct);

        return caixas.Select(caixa =>
        {
            var operacao = operacoes.SingleOrDefault(x => x.CaixaId == caixa.Id);
            return new CaixaResumoDto(
                caixa.Id, caixa.Codigo, caixa.Nome, operacao is not null,
                operacao?.UsuarioAberturaId,
                operacao is not null && operadores.TryGetValue(operacao.UsuarioAberturaId, out var nome) ? nome : null,
                operacao?.AbertoEmUtc,
                podeAbrir,
                podeConfigurar,
                operacao?.Id,
                operacao?.ValorInicial,
                podeFechar && (operacao?.UsuarioAberturaId == usuarioId || podeConfigurar),
                podeMovimentar && (operacao?.UsuarioAberturaId == usuarioId || podeConfigurar));
        }).ToArray();
    }

    public async Task<ConfiguracaoPagamentoDto> ObterConfiguracaoPagamentoAsync(Guid filialId, CancellationToken ct)
    {
        await ExigirAcessoAsync(filialId, "caixa.consultar", ct);
        var configuracao = await db.ConfiguracoesPagamentoFiliais.AsNoTracking()
            .SingleOrDefaultAsync(x => x.FilialId == filialId, ct);
        return configuracao is null
            ? new ConfiguracaoPagamentoDto(false, null, null, null, null, null)
            : new ConfiguracaoPagamentoDto(true, configuracao.PermitePagamentoDividido,
                configuracao.ExigeRecebidoDinheiro, configuracao.ExigeRecebidoPix,
                configuracao.ExigeRecebidoCredito, configuracao.ExigeRecebidoDebito);
    }

    public async Task<IReadOnlyList<FechamentoHistoricoDto>> ListarFechamentosAsync(Guid filialId, CancellationToken ct)
    {
        await ExigirAcessoAsync(filialId, "caixa.consultar", ct);
        var operacoes = await (from operacao in db.OperacoesCaixa.AsNoTracking()
                               join caixa in db.Caixas.AsNoTracking() on operacao.CaixaId equals caixa.Id
                               where operacao.FilialId == filialId && operacao.EncerradoEmUtc != null
                               orderby operacao.EncerradoEmUtc descending
                               select new
                               {
                                   operacao.Id, operacao.CaixaId, caixa.Codigo, caixa.Nome,
                                   operacao.AbertoEmUtc, Encerrado = operacao.EncerradoEmUtc!.Value,
                                   operacao.UsuarioAberturaId, operacao.UsuarioEncerramentoId,
                                   operacao.ValorInicial, operacao.DinheiroEsperado, operacao.PixEsperado,
                                   operacao.CreditoEsperado, operacao.DebitoEsperado,
                                   operacao.DinheiroDeclarado, operacao.PixDeclarado,
                                   operacao.CreditoDeclarado, operacao.DebitoDeclarado,
                                   operacao.JustificativaFechamento
                               }).Take(50).ToListAsync(ct);
        if (operacoes.Count == 0) return [];
        var ids = operacoes.Select(x => x.Id).ToArray();
        var movimentos = await db.MovimentacoesCaixa.AsNoTracking().Where(x => ids.Contains(x.OperacaoCaixaId))
            .GroupBy(x => new { x.OperacaoCaixaId, x.Tipo })
            .Select(g => new { g.Key.OperacaoCaixaId, g.Key.Tipo, Total = g.Sum(x => x.Valor) })
            .ToListAsync(ct);
        var totais = movimentos.ToDictionary(x => (x.OperacaoCaixaId, x.Tipo), x => x.Total);
        var nomes = await NomesUsuariosAsync(operacoes.SelectMany(x =>
            x.UsuarioEncerramentoId is Guid encerramento ? new[] { x.UsuarioAberturaId, encerramento } : new[] { x.UsuarioAberturaId }), ct);
        return operacoes.Select(x => new FechamentoHistoricoDto(
            x.Id, x.CaixaId, x.Codigo, x.Nome, x.AbertoEmUtc, x.Encerrado,
            nomes.GetValueOrDefault(x.UsuarioAberturaId, "Operador"),
            x.UsuarioEncerramentoId is Guid uid ? nomes.GetValueOrDefault(uid, "Usuário") : "Usuário",
            x.ValorInicial, x.DinheiroEsperado ?? 0m, x.PixEsperado ?? 0m,
            x.CreditoEsperado ?? 0m, x.DebitoEsperado ?? 0m,
            x.DinheiroDeclarado ?? 0m, x.PixDeclarado ?? 0m,
            x.CreditoDeclarado ?? 0m, x.DebitoDeclarado ?? 0m,
            totais.GetValueOrDefault((x.Id, TipoMovimentacaoCaixa.Suprimento)),
            totais.GetValueOrDefault((x.Id, TipoMovimentacaoCaixa.Sangria)),
            x.JustificativaFechamento)).ToArray();
    }

    public async Task<ConfiguracaoPagamentoDto> AtualizarConfiguracaoPagamentoAsync(
        Guid filialId, ConfigurarPagamentoRequest? request, CancellationToken ct)
    {
        await ExigirAcessoAsync(filialId, "caixa.configurar", ct);
        if (request?.PermitePagamentoDividido is null || request.ExigeRecebidoDinheiro is null ||
            request.ExigeRecebidoPix is null || request.ExigeRecebidoCredito is null ||
            request.ExigeRecebidoDebito is null)
            throw CaixaException.Validacao("Defina pagamento dividido e a exigência de valor recebido para cada forma.");

        var configuracao = await db.ConfiguracoesPagamentoFiliais
            .SingleOrDefaultAsync(x => x.FilialId == filialId, ct);
        if (configuracao is null)
        {
            configuracao = new ConfiguracaoPagamentoFilial
            {
                EmpresaId = ExigirEmpresa(),
                FilialId = filialId
            };
            db.ConfiguracoesPagamentoFiliais.Add(configuracao);
        }
        configuracao.PermitePagamentoDividido = request.PermitePagamentoDividido.Value;
        configuracao.ExigeRecebidoDinheiro = request.ExigeRecebidoDinheiro.Value;
        configuracao.ExigeRecebidoPix = request.ExigeRecebidoPix.Value;
        configuracao.ExigeRecebidoCredito = request.ExigeRecebidoCredito.Value;
        configuracao.ExigeRecebidoDebito = request.ExigeRecebidoDebito.Value;
        await db.SaveChangesAsync(ct);
        return await ObterConfiguracaoPagamentoAsync(filialId, ct);
    }

    public async Task<CaixaResumoDto> CriarAsync(Guid filialId, CriarCaixaRequest? request, CancellationToken ct)
    {
        await ExigirAcessoAsync(filialId, "caixa.configurar", ct);
        await using var transacao = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;
        await ValidarLimiteContratadoAsync(ct);
        var codigo = request?.Codigo?.Trim();
        var nome = request?.Nome?.Trim();
        if (string.IsNullOrWhiteSpace(codigo) || codigo.Length > 30)
            throw CaixaException.Validacao("Informe um código de caixa com até 30 caracteres.", "codigo");
        if (string.IsNullOrWhiteSpace(nome) || nome.Length > 100)
            throw CaixaException.Validacao("Informe um nome de caixa com até 100 caracteres.", "nome");
        if (await db.Caixas.AnyAsync(x => x.FilialId == filialId && x.Codigo == codigo, ct))
            throw CaixaException.Conflito("Já existe um caixa com esse código nesta filial.");

        var caixa = new Caixa
        {
            EmpresaId = ExigirEmpresa(),
            FilialId = filialId,
            Codigo = codigo,
            Nome = nome
        };
        db.Caixas.Add(caixa);
        await db.SaveChangesAsync(ct);
        if (transacao is not null) await transacao.CommitAsync(ct);
        return new CaixaResumoDto(caixa.Id, caixa.Codigo, caixa.Nome, false, null, null, null, false);
    }

    public Task<CaixaResumoDto> AbrirAsync(Guid filialId, Guid caixaId, CancellationToken ct)
        => AbrirAsync(filialId, caixaId, 0m, ct);

    public async Task<CaixaResumoDto> AbrirAsync(Guid filialId, Guid caixaId, decimal valorInicial, CancellationToken ct)
    {
        var usuarioId = await ExigirAcessoAsync(filialId, "caixa.abrir", ct);
        if (valorInicial < 0 || valorInicial > 999999999999m || decimal.Round(valorInicial, 2) != valorInicial)
            throw CaixaException.Validacao("Informe um valor inicial entre zero e 999.999.999.999,00 com até duas casas decimais.", "valorInicial");
        var caixa = await db.Caixas.SingleOrDefaultAsync(
            x => x.Id == caixaId && x.FilialId == filialId && x.Ativo, ct)
            ?? throw CaixaException.NaoEncontrado("O caixa não foi encontrado ou está inativo.");
        if (await db.OperacoesCaixa.AnyAsync(
                x => x.CaixaId == caixaId && x.EncerradoEmUtc == null, ct))
            throw CaixaException.Conflito("Este caixa já está aberto.");

        var operacao = new OperacaoCaixa
        {
            EmpresaId = ExigirEmpresa(),
            FilialId = filialId,
            CaixaId = caixaId,
            UsuarioAberturaId = usuarioId,
            AbertoEmUtc = timeProvider.GetUtcNow().UtcDateTime,
            ValorInicial = valorInicial
        };
        db.OperacoesCaixa.Add(operacao);
        await db.SaveChangesAsync(ct);
        var nomeOperador = await db.Usuarios.AsNoTracking()
            .Where(x => x.Id == usuarioId)
            .Select(x => x.Nome)
            .SingleAsync(ct);
        return new CaixaResumoDto(
            caixa.Id, caixa.Codigo, caixa.Nome, true, usuarioId, nomeOperador, operacao.AbertoEmUtc,
            false, false, operacao.Id, valorInicial);
    }

    public async Task<IReadOnlyList<MovimentacaoCaixaDto>> RegistrarMovimentacaoAsync(
        Guid filialId, Guid caixaId, MovimentacaoCaixaRequest? request, CancellationToken ct)
    {
        var usuarioId = await ExigirAcessoAsync(filialId, "caixa.movimentar", ct);
        if (request is null || !Enum.IsDefined(request.Tipo) || request.Valor <= 0 ||
            request.Valor > 999999999999m || decimal.Round(request.Valor, 2) != request.Valor ||
            string.IsNullOrWhiteSpace(request.Justificativa) || request.Justificativa.Trim().Length > 500)
            throw CaixaException.Validacao("Informe tipo, valor positivo com até duas casas decimais e justificativa de até 500 caracteres.");
        await using var transacao = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        var operacao = await ObterOperacaoDoOperadorAsync(filialId, caixaId, usuarioId, ct);
        var movimento = new MovimentacaoCaixa
        {
            EmpresaId = ExigirEmpresa(), FilialId = filialId, OperacaoCaixaId = operacao.Id,
            UsuarioId = usuarioId, Tipo = request.Tipo, Valor = request.Valor,
            Justificativa = request.Justificativa.Trim(), OcorridaEmUtc = timeProvider.GetUtcNow().UtcDateTime
        };
        db.MovimentacoesCaixa.Add(movimento);
        await db.SaveChangesAsync(ct);
        if (transacao is not null) await transacao.CommitAsync(ct);
        return await ListarMovimentacoesAsync(operacao.Id, ct);
    }

    public async Task<FechamentoCaixaDto> FecharAsync(
        Guid filialId, Guid caixaId, FecharCaixaRequest? request, CancellationToken ct)
    {
        var usuarioId = await ExigirAcessoAsync(filialId, "caixa.fechar", ct);
        if (request is null || request.Dinheiro < 0 ||
            new[] { request.Dinheiro, request.Pix, request.Credito, request.Debito }.Any(x =>
                Math.Abs(x) > 999999999999m || decimal.Round(x, 2) != x) || request.Justificativa?.Length > 500)
            throw CaixaException.Validacao("Informe dinheiro não negativo, valores por forma com até duas casas decimais e justificativa de até 500 caracteres.");
        await using var transacao = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        var operacao = await ObterOperacaoDoOperadorAsync(filialId, caixaId, usuarioId, ct);
        if (await db.Vendas.AnyAsync(x => x.OperacaoCaixaId == operacao.Id &&
                (x.Status == StatusVenda.EmAndamento || x.Status == StatusVenda.Suspensa), ct))
            throw CaixaException.Conflito("Finalize, cancele ou retome as vendas pendentes antes de fechar o caixa.");

        var vendasFinalizadas = await db.Vendas.AsNoTracking()
            .Where(x => x.OperacaoCaixaId == operacao.Id &&
                (x.Status == StatusVenda.Finalizada || x.Status == StatusVenda.Cancelada))
            .Select(x => x.Id).ToListAsync(ct);
        var pagamentos = await db.PagamentosVenda.AsNoTracking()
            .Where(x => vendasFinalizadas.Contains(x.VendaId)).ToListAsync(ct);
        var devolucoesEmOutraOperacao = await (from devolucao in db.DevolucoesVendas.AsNoTracking()
                                                join venda in db.Vendas.AsNoTracking() on devolucao.VendaId equals venda.Id
                                                join pagamento in db.PagamentosDevolucoesVendas.AsNoTracking()
                                                    on devolucao.Id equals pagamento.DevolucaoVendaId
                                                where devolucao.OperacaoCaixaId == operacao.Id && venda.OperacaoCaixaId != operacao.Id
                                                group pagamento by pagamento.Forma into g
                                                select new { Forma = g.Key, Valor = g.Sum(p => p.Valor) })
            .ToDictionaryAsync(x => x.Forma, x => x.Valor, ct);
        var movimentos = await db.MovimentacoesCaixa.AsNoTracking()
            .Where(x => x.OperacaoCaixaId == operacao.Id).ToListAsync(ct);
        decimal Total(FormaPagamento forma) => pagamentos.Where(x => x.Forma == forma)
            .Sum(x => x.Estorno ? -x.Valor : x.Valor) - devolucoesEmOutraOperacao.GetValueOrDefault(forma);
        var dinheiroEsperado = operacao.ValorInicial + Total(FormaPagamento.Dinheiro) +
            movimentos.Where(x => x.Tipo == TipoMovimentacaoCaixa.Suprimento).Sum(x => x.Valor) -
            movimentos.Where(x => x.Tipo == TipoMovimentacaoCaixa.Sangria).Sum(x => x.Valor);
        var pixEsperado = Total(FormaPagamento.Pix);
        var creditoEsperado = Total(FormaPagamento.Credito);
        var debitoEsperado = Total(FormaPagamento.Debito);
        var divergente = request.Dinheiro != dinheiroEsperado || request.Pix != pixEsperado ||
            request.Credito != creditoEsperado || request.Debito != debitoEsperado;
        var justificativa = request.Justificativa?.Trim();
        if (divergente && string.IsNullOrWhiteSpace(justificativa))
            throw CaixaException.Validacao("Informe uma justificativa para a divergência do fechamento.", "justificativa");

        operacao.DinheiroEsperado = dinheiroEsperado; operacao.PixEsperado = pixEsperado;
        operacao.CreditoEsperado = creditoEsperado; operacao.DebitoEsperado = debitoEsperado;
        operacao.DinheiroDeclarado = request.Dinheiro; operacao.PixDeclarado = request.Pix;
        operacao.CreditoDeclarado = request.Credito; operacao.DebitoDeclarado = request.Debito;
        operacao.JustificativaFechamento = string.IsNullOrWhiteSpace(justificativa) ? null : justificativa;
        operacao.EncerradoEmUtc = timeProvider.GetUtcNow().UtcDateTime;
        operacao.UsuarioEncerramentoId = usuarioId;
        await db.SaveChangesAsync(ct);
        if (transacao is not null) await transacao.CommitAsync(ct);
        return new FechamentoCaixaDto(operacao.Id, operacao.EncerradoEmUtc.Value,
            dinheiroEsperado, pixEsperado, creditoEsperado, debitoEsperado,
            request.Dinheiro, request.Pix, request.Credito, request.Debito,
            request.Dinheiro - dinheiroEsperado, request.Pix - pixEsperado,
            request.Credito - creditoEsperado, request.Debito - debitoEsperado,
            operacao.JustificativaFechamento);
    }

    private async Task<OperacaoCaixa> ObterOperacaoDoOperadorAsync(
        Guid filialId, Guid caixaId, Guid usuarioId, CancellationToken ct)
    {
        var operacao = await db.OperacoesCaixa.SingleOrDefaultAsync(x => x.CaixaId == caixaId &&
            x.FilialId == filialId && x.EncerradoEmUtc == null, ct)
            ?? throw CaixaException.Conflito("Não há uma operação aberta neste caixa.");
        if (operacao.UsuarioAberturaId != usuarioId &&
            !await autorizacao.TemPermissaoAsync(usuarioId, "caixa.configurar", ct))
            throw CaixaException.Proibido("Somente o operador responsável ou um gerente autorizado pode movimentar ou fechar este caixa.");
        return operacao;
    }

    private async Task<IReadOnlyList<MovimentacaoCaixaDto>> ListarMovimentacoesAsync(Guid operacaoId, CancellationToken ct)
        => await db.MovimentacoesCaixa.AsNoTracking().Where(x => x.OperacaoCaixaId == operacaoId)
            .OrderByDescending(x => x.OcorridaEmUtc)
            .Select(x => new MovimentacaoCaixaDto(x.Id, x.Tipo, x.Valor, x.Justificativa, x.OcorridaEmUtc))
            .ToListAsync(ct);

    private async Task<Guid> ExigirAcessoAsync(Guid filialId, string permissao, CancellationToken ct)
    {
        var usuarioId = await ExigirPermissaoAsync(permissao, ct);
        if (!await db.Filiais.AnyAsync(x => x.Id == filialId && x.Ativa, ct) ||
            !await db.UsuariosFiliais.AnyAsync(x => x.UsuarioId == usuarioId && x.FilialId == filialId, ct))
            throw CaixaException.NaoEncontrado("A filial não foi encontrada para este usuário.");
        return usuarioId;
    }

    private async Task ValidarLimiteContratadoAsync(CancellationToken ct)
    {
        var empresaId = ExigirEmpresa();
        var limitesAtivos = await db.Assinaturas.AsNoTracking()
            .Where(x => x.EmpresaId == empresaId && x.Situacao == SituacaoAssinatura.Ativa)
            .Select(x => x.MaxCaixas)
            .ToListAsync(ct);
        if (limitesAtivos.Count != 1 || limitesAtivos[0] < 0)
            throw CaixaException.Conflito("Não foi possível validar o limite de caixas da assinatura ativa.");

        var quantidade = await db.Caixas.CountAsync(x => x.EmpresaId == empresaId, ct);
        if (quantidade >= limitesAtivos[0])
            throw CaixaException.Conflito("O limite de caixas contratado para esta empresa foi atingido.");
    }

    private async Task<Guid> ExigirPermissaoAsync(string codigo, CancellationToken ct)
    {
        var usuarioId = usuarioAtual.UsuarioId is Guid id && id != Guid.Empty
            ? id
            : throw CaixaException.NaoAutenticado("A sessão do usuário não está disponível.");
        _ = ExigirEmpresa();
        if (!await autorizacao.TemPermissaoAsync(usuarioId, codigo, ct))
            throw CaixaException.Proibido("Seu usuário não tem permissão para esta operação.");
        return usuarioId;
    }

    private Guid ExigirEmpresa()
        => usuarioAtual.EmpresaId is Guid id && id != Guid.Empty
            ? id
            : throw CaixaException.NaoAutenticado("A empresa da sessão não está disponível.");

    private async Task<Dictionary<Guid, string>> NomesUsuariosAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var lista = ids.Distinct().ToArray();
        return await db.Usuarios.AsNoTracking().Where(x => lista.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.Nome, ct);
    }
}

public sealed record FilialCaixaDto(
    Guid Id, string Codigo, string Nome, bool PodeAbrir, bool PodeConfigurar);
public sealed record CaixaResumoDto(
    Guid Id, string Codigo, string Nome, bool Aberto,
    Guid? OperadorId, string? OperadorNome, DateTime? AbertoEmUtc,
    bool PodeAbrir = false, bool PodeConfigurar = false,
    Guid? OperacaoId = null, decimal? ValorInicial = null,
    bool PodeFechar = false, bool PodeMovimentar = false);
public sealed record CriarCaixaRequest(string? Codigo, string? Nome);
public sealed record MovimentacaoCaixaRequest(TipoMovimentacaoCaixa Tipo, decimal Valor, string? Justificativa);
public sealed record MovimentacaoCaixaDto(Guid Id, TipoMovimentacaoCaixa Tipo,
    decimal Valor, string Justificativa, DateTime OcorridaEmUtc);
public sealed record FecharCaixaRequest(decimal Dinheiro, decimal Pix, decimal Credito, decimal Debito,
    string? Justificativa);
public sealed record FechamentoCaixaDto(Guid OperacaoId, DateTime EncerradoEmUtc,
    decimal DinheiroEsperado, decimal PixEsperado, decimal CreditoEsperado, decimal DebitoEsperado,
    decimal DinheiroDeclarado, decimal PixDeclarado, decimal CreditoDeclarado, decimal DebitoDeclarado,
    decimal DiferencaDinheiro, decimal DiferencaPix, decimal DiferencaCredito, decimal DiferencaDebito,
    string? Justificativa);
public sealed record FechamentoHistoricoDto(Guid OperacaoId, Guid CaixaId, string CaixaCodigo, string CaixaNome,
    DateTime AbertoEmUtc, DateTime EncerradoEmUtc, string OperadorAbertura, string OperadorFechamento,
    decimal ValorInicial, decimal DinheiroEsperado, decimal PixEsperado, decimal CreditoEsperado, decimal DebitoEsperado,
    decimal DinheiroDeclarado, decimal PixDeclarado, decimal CreditoDeclarado, decimal DebitoDeclarado,
    decimal TotalSuprimentos, decimal TotalSangrias, string? Justificativa)
{
    public decimal DiferencaDinheiro => DinheiroDeclarado - DinheiroEsperado;
    public decimal DiferencaPix => PixDeclarado - PixEsperado;
    public decimal DiferencaCredito => CreditoDeclarado - CreditoEsperado;
    public decimal DiferencaDebito => DebitoDeclarado - DebitoEsperado;
}
public sealed record AbrirCaixaRequest(decimal ValorInicial = 0m);
public sealed record ConfigurarPagamentoRequest(
    bool? PermitePagamentoDividido,
    bool? ExigeRecebidoDinheiro,
    bool? ExigeRecebidoPix,
    bool? ExigeRecebidoCredito,
    bool? ExigeRecebidoDebito);
public sealed record ConfiguracaoPagamentoDto(
    bool Configurado,
    bool? PermitePagamentoDividido,
    bool? ExigeRecebidoDinheiro,
    bool? ExigeRecebidoPix,
    bool? ExigeRecebidoCredito,
    bool? ExigeRecebidoDebito);

public sealed class CaixaException(int statusCode, string mensagem, string campo = "caixa") : Exception(mensagem)
{
    public int StatusCode { get; } = statusCode;
    public string Campo { get; } = campo;
    public static CaixaException Validacao(string mensagem, string campo = "caixa") => new(400, mensagem, campo);
    public static CaixaException NaoAutenticado(string mensagem) => new(401, mensagem);
    public static CaixaException Proibido(string mensagem) => new(403, mensagem);
    public static CaixaException NaoEncontrado(string mensagem) => new(404, mensagem);
    public static CaixaException Conflito(string mensagem) => new(409, mensagem);
}
