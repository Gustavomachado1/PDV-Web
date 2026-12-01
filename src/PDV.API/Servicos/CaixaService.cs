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
        var caixas = await db.Caixas.AsNoTracking()
            .Where(x => x.FilialId == filialId && x.Ativo)
            .OrderBy(x => x.Codigo)
            .Select(x => new { x.Id, x.Codigo, x.Nome })
            .ToListAsync(ct);
        var ids = caixas.Select(x => x.Id).ToArray();
        var operacoes = await db.OperacoesCaixa.AsNoTracking()
            .Where(x => x.FilialId == filialId && ids.Contains(x.CaixaId) && x.EncerradoEmUtc == null)
            .Select(x => new { x.CaixaId, x.UsuarioAberturaId, x.AbertoEmUtc })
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
                podeConfigurar);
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

    public async Task<CaixaResumoDto> AbrirAsync(Guid filialId, Guid caixaId, CancellationToken ct)
    {
        var usuarioId = await ExigirAcessoAsync(filialId, "caixa.abrir", ct);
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
            AbertoEmUtc = timeProvider.GetUtcNow().UtcDateTime
        };
        db.OperacoesCaixa.Add(operacao);
        await db.SaveChangesAsync(ct);
        var nomeOperador = await db.Usuarios.AsNoTracking()
            .Where(x => x.Id == usuarioId)
            .Select(x => x.Nome)
            .SingleAsync(ct);
        return new CaixaResumoDto(
            caixa.Id, caixa.Codigo, caixa.Nome, true, usuarioId, nomeOperador, operacao.AbertoEmUtc, false);
    }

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
    bool PodeAbrir = false, bool PodeConfigurar = false);
public sealed record CriarCaixaRequest(string? Codigo, string? Nome);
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
