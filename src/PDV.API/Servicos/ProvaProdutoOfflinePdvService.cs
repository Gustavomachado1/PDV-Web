using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace PDV.API.Servicos;

public sealed class ProvaProdutoOfflinePdvService
{
    private static readonly TimeSpan Validade = TimeSpan.FromHours(8);
    private readonly IDataProtector _protetor;
    private readonly TimeProvider _relogio;

    public ProvaProdutoOfflinePdvService(
        IDataProtectionProvider protecao,
        TimeProvider relogio)
    {
        _protetor = protecao.CreateProtector("PDV.Pdv.ProvaProdutoOffline.v1");
        _relogio = relogio;
    }

    public string Emitir(
        Guid empresaId,
        Guid filialId,
        Guid caixaId,
        Guid operacaoId,
        Guid operadorId,
        Guid snapshotId,
        ProdutoConsultaPdvDto produto)
    {
        var emitidaEmUtc = _relogio.GetUtcNow().UtcDateTime;
        var prova = new ProdutoOfflinePdv(
            empresaId, filialId, caixaId, operacaoId, operadorId, snapshotId,
            produto.ProdutoId, produto.Descricao, produto.UnidadeMedida,
            produto.Pesavel, produto.PrecisaoQuantidade, produto.Cortesia,
            produto.PrecoVenda, produto.EstoqueConfigurado,
            produto.QuantidadeEstoque, produto.Disponivel,
            emitidaEmUtc, emitidaEmUtc.Add(Validade));
        return _protetor.Protect(JsonSerializer.Serialize(prova));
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
        out ProdutoOfflinePdv? prova)
    {
        prova = null;
        if (string.IsNullOrWhiteSpace(token) || token.Length > 8192 ||
            ocorridaEmUtc.Kind != DateTimeKind.Utc)
            return false;

        try
        {
            prova = JsonSerializer.Deserialize<ProdutoOfflinePdv>(_protetor.Unprotect(token));
        }
        catch (CryptographicException)
        {
            return false;
        }
        catch (JsonException)
        {
            return false;
        }

        if (prova is not null &&
            prova.EmpresaId == empresaId &&
            prova.FilialId == filialId &&
            prova.CaixaId == caixaId &&
            prova.OperacaoId == operacaoId &&
            prova.OperadorId == operadorId &&
            prova.SnapshotId == snapshotId &&
            prova.ProdutoId != Guid.Empty &&
            prova.EmitidaEmUtc <= ocorridaEmUtc &&
            ocorridaEmUtc < prova.ExpiraEmUtc &&
            prova.ExpiraEmUtc - prova.EmitidaEmUtc == Validade &&
            (prova.PrecoVenda > 0 || (prova.PrecoVenda == 0 && prova.Cortesia)) &&
            prova.EstoqueConfigurado &&
            prova.Disponivel &&
            prova.PrecisaoQuantidade is >= 0 and <= 6 &&
            !string.IsNullOrWhiteSpace(prova.Descricao) &&
            prova.Descricao.Length <= 200 &&
            !string.IsNullOrWhiteSpace(prova.UnidadeMedida) &&
            prova.UnidadeMedida.Length <= 30)
            return true;

        prova = null;
        return false;
    }
}

public sealed record ProdutoOfflinePdv(
    Guid EmpresaId,
    Guid FilialId,
    Guid CaixaId,
    Guid OperacaoId,
    Guid OperadorId,
    Guid SnapshotId,
    Guid ProdutoId,
    string Descricao,
    string UnidadeMedida,
    bool Pesavel,
    int PrecisaoQuantidade,
    bool Cortesia,
    decimal? PrecoVenda,
    bool EstoqueConfigurado,
    decimal QuantidadeEstoque,
    bool Disponivel,
    DateTime EmitidaEmUtc,
    DateTime ExpiraEmUtc);
