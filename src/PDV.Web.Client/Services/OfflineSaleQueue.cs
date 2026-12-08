using Microsoft.JSInterop;

namespace PDV.Web.Client.Services;

public sealed class OfflineSaleQueue(IJSRuntime js)
{
    public async Task<bool> EnfileirarAsync(OfflineSaleQueueEntry venda, CancellationToken ct = default)
    {
        await using var modulo = await AbrirModuloAsync(ct);
        return await modulo.InvokeAsync<bool>("enfileirarVenda", ct, venda);
    }

    public async Task<IReadOnlyList<OfflineSaleQueueEntry>> ListarPendentesAsync(
        string escopo, CancellationToken ct = default)
    {
        await using var modulo = await AbrirModuloAsync(ct);
        return await modulo.InvokeAsync<OfflineSaleQueueEntry[]>("listarVendasPendentes", ct, escopo);
    }

    public async Task ConfirmarSincronizadaAsync(
        Guid vendaOfflineId, Guid vendaServidorId, DateTime sincronizadaEmUtc, CancellationToken ct = default)
    {
        await using var modulo = await AbrirModuloAsync(ct);
        await modulo.InvokeVoidAsync("confirmarVendaSincronizada", ct,
            vendaOfflineId, vendaServidorId, sincronizadaEmUtc);
    }

    public async Task<IReadOnlyList<OfflineSaleSyncedEntry>> ListarSincronizadasAsync(
        string escopo, CancellationToken ct = default)
    {
        await using var modulo = await AbrirModuloAsync(ct);
        return await modulo.InvokeAsync<OfflineSaleSyncedEntry[]>("listarVendasSincronizadas", ct, escopo);
    }

    private async ValueTask<IJSObjectReference> AbrirModuloAsync(CancellationToken ct)
        => await js.InvokeAsync<IJSObjectReference>("import", ct, "./js/offlineCatalogStore.js");
}

public sealed record OfflineSaleQueueEntry(
    Guid Id,
    string Scope,
    string SnapshotId,
    Guid EmpresaId,
    Guid FilialId,
    Guid CaixaId,
    Guid OperacaoId,
    Guid OperadorId,
    DateTime CriadaEmUtc,
    IReadOnlyList<OfflineSaleQueueItem> Itens,
    IReadOnlyList<OfflineSaleQueuePayment> Pagamentos,
    decimal Total,
    Guid? AutorizacaoOfflineId = null,
    string? ConcessaoProtegida = null,
    Guid? AutorizacaoGerencialOfflineId = null,
    string? ConcessaoGerencialOfflineProtegida = null);

public sealed record OfflineSaleQueueItem(
    Guid ProdutoId,
    string Descricao,
    string UnidadeMedida,
    bool Pesavel,
    int PrecisaoQuantidade,
    bool Cortesia,
    decimal Quantidade,
    decimal PrecoUnitario,
    decimal Subtotal,
    string? ConcessaoProdutoOffline = null);

public sealed record OfflineSaleQueuePayment(int Forma, decimal Valor, decimal? ValorRecebido);

public sealed record OfflineSaleSyncedEntry(
    Guid Id,
    string Scope,
    string SnapshotId,
    Guid EmpresaId,
    Guid FilialId,
    Guid CaixaId,
    Guid OperacaoId,
    Guid OperadorId,
    DateTime CriadaEmUtc,
    IReadOnlyList<OfflineSaleQueueItem> Itens,
    IReadOnlyList<OfflineSaleQueuePayment> Pagamentos,
    decimal Total,
    Guid ServerSaleId,
    DateTime SincronizadaEmUtc,
    Guid? AutorizacaoOfflineId = null,
    string? ConcessaoProtegida = null,
    Guid? AutorizacaoGerencialOfflineId = null,
    string? ConcessaoGerencialOfflineProtegida = null);
