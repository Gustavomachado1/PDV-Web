using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using PDV.Domain;

namespace PDV.API.Servicos;

public sealed class AutorizacaoOfflinePdvService
{
    private static readonly TimeSpan Validade = TimeSpan.FromHours(8);
    private readonly IDataProtector _protetor;
    private readonly TimeProvider _relogio;

    public AutorizacaoOfflinePdvService(
        IDataProtectionProvider protecao, TimeProvider relogio)
    {
        _protetor = protecao.CreateProtector("PDV.Pdv.AutorizacaoOffline.v1");
        _relogio = relogio;
    }

    public AutorizacaoOfflinePdvDto Emitir(
        Guid empresaId,
        Guid filialId,
        Guid caixaId,
        Guid operacaoId,
        Guid operadorId,
        Guid snapshotId,
        bool permitePagamentoDividido,
        bool exigeRecebidoDinheiro,
        bool exigeRecebidoCredito,
        bool exigeRecebidoDebito)
    {
        if (new[] { empresaId, filialId, caixaId, operacaoId, operadorId, snapshotId }.Any(id => id == Guid.Empty))
            throw new ArgumentException("A autorização offline exige identificadores válidos.");

        var emitidaEmUtc = _relogio.GetUtcNow().UtcDateTime;
        var concessao = new ConcessaoOfflinePdv(
            Guid.NewGuid(), empresaId, filialId, caixaId, operacaoId, operadorId, snapshotId,
            emitidaEmUtc, emitidaEmUtc.Add(Validade), 20, 2000m,
            [FormaPagamento.Dinheiro, FormaPagamento.Credito, FormaPagamento.Debito],
            permitePagamentoDividido, exigeRecebidoDinheiro,
            exigeRecebidoCredito, exigeRecebidoDebito);
        var token = _protetor.Protect(JsonSerializer.Serialize(concessao));

        return new AutorizacaoOfflinePdvDto(
            concessao.Id, empresaId, filialId, caixaId, operacaoId, operadorId, snapshotId,
            emitidaEmUtc, concessao.ExpiraEmUtc, concessao.LimiteVendas,
            concessao.LimiteValorTotal, concessao.FormasPagamento,
            concessao.PermitePagamentoDividido, concessao.ExigeRecebidoDinheiro,
            concessao.ExigeRecebidoCredito, concessao.ExigeRecebidoDebito, token);
    }

    public bool TentarValidar(
        string? token, Guid empresaId, Guid filialId, Guid caixaId,
        Guid operacaoId, Guid operadorId, out ConcessaoOfflinePdv? concessao)
    {
        if (!TentarLerConcessao(token, out concessao))
            return false;

        if (concessao is null)
            return false;

        var agora = _relogio.GetUtcNow().UtcDateTime;
        if (IdentidadeCorreta(concessao, empresaId, filialId, caixaId, operacaoId, operadorId) &&
            concessao.EmitidaEmUtc <= agora && concessao.ExpiraEmUtc > agora)
            return true;

        concessao = null;
        return false;
    }

    public bool TentarValidarVenda(
        string? token,
        Guid empresaId,
        Guid filialId,
        Guid caixaId,
        Guid operacaoId,
        Guid operadorId,
        Guid snapshotId,
        DateTime ocorridaEmUtc,
        out ConcessaoOfflinePdv? concessao)
    {
        if (!TentarLerConcessao(token, out concessao) || concessao is null)
        {
            concessao = null;
            return false;
        }

        var limiteFuturo = _relogio.GetUtcNow().UtcDateTime.AddMinutes(5);
        if (IdentidadeCorreta(concessao, empresaId, filialId, caixaId, operacaoId, operadorId) &&
            concessao.SnapshotId == snapshotId &&
            ocorridaEmUtc.Kind == DateTimeKind.Utc &&
            ocorridaEmUtc >= concessao.EmitidaEmUtc &&
            ocorridaEmUtc < concessao.ExpiraEmUtc &&
            ocorridaEmUtc <= limiteFuturo)
            return true;

        concessao = null;
        return false;
    }

    private bool TentarLerConcessao(string? token, out ConcessaoOfflinePdv? concessao)
    {
        concessao = null;
        if (string.IsNullOrWhiteSpace(token) || token.Length > 8192)
            return false;

        try
        {
            concessao = JsonSerializer.Deserialize<ConcessaoOfflinePdv>(_protetor.Unprotect(token));
        }
        catch (CryptographicException)
        {
            return false;
        }
        catch (JsonException)
        {
            return false;
        }

        return concessao is not null &&
            concessao.Id != Guid.Empty &&
            concessao.SnapshotId != Guid.Empty &&
            concessao.LimiteVendas == 20 &&
            concessao.LimiteValorTotal == 2000m &&
            concessao.ExpiraEmUtc - concessao.EmitidaEmUtc == Validade &&
            concessao.FormasPagamento is not null &&
            concessao.FormasPagamento.SequenceEqual(
                [FormaPagamento.Dinheiro, FormaPagamento.Credito, FormaPagamento.Debito]);
    }

    private static bool IdentidadeCorreta(
        ConcessaoOfflinePdv concessao,
        Guid empresaId,
        Guid filialId,
        Guid caixaId,
        Guid operacaoId,
        Guid operadorId)
        => concessao.EmpresaId == empresaId &&
            concessao.FilialId == filialId &&
            concessao.CaixaId == caixaId &&
            concessao.OperacaoId == operacaoId &&
            concessao.OperadorId == operadorId;
}

public sealed record AutorizacaoOfflinePdvDto(
    Guid Id,
    Guid EmpresaId,
    Guid FilialId,
    Guid CaixaId,
    Guid OperacaoId,
    Guid OperadorId,
    Guid SnapshotId,
    DateTime EmitidaEmUtc,
    DateTime ExpiraEmUtc,
    int LimiteVendas,
    decimal LimiteValorTotal,
    IReadOnlyList<FormaPagamento> FormasPagamento,
    bool PermitePagamentoDividido,
    bool ExigeRecebidoDinheiro,
    bool ExigeRecebidoCredito,
    bool ExigeRecebidoDebito,
    string ConcessaoProtegida);

public sealed record ConcessaoOfflinePdv(
    Guid Id,
    Guid EmpresaId,
    Guid FilialId,
    Guid CaixaId,
    Guid OperacaoId,
    Guid OperadorId,
    Guid SnapshotId,
    DateTime EmitidaEmUtc,
    DateTime ExpiraEmUtc,
    int LimiteVendas,
    decimal LimiteValorTotal,
    IReadOnlyList<FormaPagamento> FormasPagamento,
    bool PermitePagamentoDividido,
    bool ExigeRecebidoDinheiro,
    bool ExigeRecebidoCredito,
    bool ExigeRecebidoDebito);
