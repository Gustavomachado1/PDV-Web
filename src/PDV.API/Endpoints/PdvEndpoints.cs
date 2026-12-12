using PDV.API.Servicos;

namespace PDV.API.Endpoints;

public static class PdvEndpoints
{
    public static IEndpointRouteBuilder MapPdvEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var grupo = endpoints.MapGroup("/api/pdv").RequireAuthorization();
        grupo.MapGet("/minhas-operacoes-abertas", async (PdvService pdv, CancellationToken ct) =>
            await ExecutarAsync(async () => Results.Ok(await pdv.ListarMinhasOperacoesAbertasAsync(ct))));
        grupo.MapGet("/caixas/{caixaId:guid}/produtos", async (
            Guid caixaId, string? busca, PdvService pdv, CancellationToken ct) =>
            await ExecutarAsync(async () => Results.Ok(await pdv.BuscarProdutosAsync(caixaId, busca, ct))));
        grupo.MapGet("/caixas/{caixaId:guid}/catalogo-offline", async (
            Guid caixaId, Guid snapshotId, int? pagina, int? tamanho,
            HttpContext http, PdvService pdv, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            http.Response.Headers.Pragma = "no-cache";
            return await ExecutarAsync(async () => Results.Ok(await pdv.ObterCatalogoOfflinePaginaAsync(
                caixaId, snapshotId, pagina ?? 1, tamanho ?? 50, ct)));
        });
        grupo.MapPost("/caixas/{caixaId:guid}/autorizacao-offline", async (
            Guid caixaId, EmitirAutorizacaoOfflinePdvRequest request,
            HttpContext http, PdvService pdv, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            http.Response.Headers.Pragma = "no-cache";
            return await ExecutarAsync(async () =>
                Results.Ok(await pdv.EmitirAutorizacaoOfflineAsync(caixaId, request.SnapshotId, ct)));
        });
        grupo.MapPost("/caixas/{caixaId:guid}/autorizacao-gerencial-offline", async (
            Guid caixaId, EmitirAutorizacaoGerencialOfflinePdvRequest request,
            HttpContext http, PdvService pdv, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            http.Response.Headers.Pragma = "no-cache";
            return await ExecutarAsync(async () =>
                Results.Ok(await pdv.EmitirAutorizacaoGerencialOfflineAsync(caixaId, request, ct)));
        });
        grupo.MapPost("/caixas/{caixaId:guid}/vendas-offline/sincronizar", async (
            Guid caixaId, VendaOfflineSincronizacaoPdvRequest request,
            HttpContext http, PdvService pdv, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            http.Response.Headers.Pragma = "no-cache";
            return await ExecutarAsync(async () =>
                Results.Ok(await pdv.SincronizarVendaOfflineAsync(caixaId, request, ct)));
        });
        grupo.MapPost("/caixas/{caixaId:guid}/vendas-offline/reconciliar", async (
            Guid caixaId, ReconciliarVendaOfflinePdvRequest request,
            HttpContext http, PdvService pdv, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            http.Response.Headers.Pragma = "no-cache";
            return await ExecutarAsync(async () =>
                Results.Ok(await pdv.ReconciliarVendaOfflineAsync(caixaId, request, ct)));
        });
        grupo.MapGet("/caixas/{caixaId:guid}/carrinho", async (
            Guid caixaId, PdvService pdv, CancellationToken ct) =>
            await ExecutarAsync(async () => Results.Ok(await pdv.ObterCarrinhoAsync(caixaId, ct))));
        grupo.MapGet("/caixas/{caixaId:guid}/vales-troca/consultar", async (
            Guid caixaId, string? codigo, Guid? clienteId, PdvService pdv, CancellationToken ct) =>
            await ExecutarAsync(async () => Results.Ok(
                await pdv.ConsultarValeTrocaAsync(caixaId, codigo, clienteId, ct))));
        grupo.MapGet("/caixas/{caixaId:guid}/clientes/{clienteId:guid}/vales-troca", async (
            Guid caixaId, Guid clienteId, PdvService pdv, CancellationToken ct) =>
            await ExecutarAsync(async () => Results.Ok(
                await pdv.ListarValesTrocaClienteAsync(caixaId, clienteId, ct))));
        grupo.MapPost("/caixas/{caixaId:guid}/carrinho/itens", async (
            Guid caixaId, AdicionarItemPdvRequest request, PdvService pdv, CancellationToken ct) =>
            await ExecutarAsync(async () => Results.Ok(await pdv.AdicionarItemAsync(caixaId, request, ct))));
        grupo.MapPut("/caixas/{caixaId:guid}/carrinho/itens/{itemId:guid}", async (
            Guid caixaId, Guid itemId, AtualizarQuantidadePdvRequest request,
            PdvService pdv, CancellationToken ct) =>
            await ExecutarAsync(async () => Results.Ok(
                await pdv.AtualizarQuantidadeAsync(caixaId, itemId, request, ct))));
        grupo.MapPost("/caixas/{caixaId:guid}/carrinho/itens/{itemId:guid}/remover", async (
            Guid caixaId, Guid itemId, RemoverItemPdvRequest request,
            PdvService pdv, CancellationToken ct) =>
            await ExecutarAsync(async () => Results.Ok(
                await pdv.RemoverItemAsync(caixaId, itemId, request, ct))));
        grupo.MapPost("/caixas/{caixaId:guid}/carrinho/suspender", async (
            Guid caixaId, PdvService pdv, CancellationToken ct) =>
            await ExecutarAsync(async () =>
            {
                await pdv.SuspenderVendaAsync(caixaId, ct);
                return Results.Ok(true);
            }));
        grupo.MapPost("/caixas/{caixaId:guid}/vendas/{vendaId:guid}/cancelar", async (
            Guid caixaId, Guid vendaId, CancelarVendaPdvRequest request, PdvService pdv, CancellationToken ct) =>
            await ExecutarAsync(async () => Results.Ok(await pdv.CancelarVendaAsync(caixaId, vendaId, request, ct))));
        grupo.MapPost("/caixas/{caixaId:guid}/carrinho/finalizar", async (
            Guid caixaId, FinalizarVendaPdvRequest request, PdvService pdv, CancellationToken ct) =>
            await ExecutarAsync(async () => Results.Ok(await pdv.FinalizarVendaAsync(caixaId, request, ct))));
        grupo.MapGet("/caixas/{caixaId:guid}/vendas-suspensas", async (
            Guid caixaId, PdvService pdv, CancellationToken ct) =>
            await ExecutarAsync(async () =>
                Results.Ok(await pdv.ListarVendasSuspensasAsync(caixaId, ct))));
        grupo.MapGet("/caixas/{caixaId:guid}/vendas-recentes", async (
            Guid caixaId, PdvService pdv, CancellationToken ct) =>
            await ExecutarAsync(async () => Results.Ok(await pdv.ListarVendasRecentesAsync(caixaId, ct))));
        grupo.MapPost("/caixas/{caixaId:guid}/vendas-suspensas/{vendaId:guid}/retomar", async (
            Guid caixaId, Guid vendaId, RetomarVendaPdvRequest request, PdvService pdv, CancellationToken ct) =>
            await ExecutarAsync(async () =>
                Results.Ok(await pdv.RetomarVendaAsync(caixaId, vendaId, request, ct))));
        return endpoints;
    }

    private static async Task<IResult> ExecutarAsync(Func<Task<IResult>> acao)
    {
        try { return await acao(); }
        catch (PdvException ex)
        {
            return ex.StatusCode switch
            {
                400 => Results.ValidationProblem(new Dictionary<string, string[]> { [ex.Campo] = [ex.Message] }),
                401 => Results.Unauthorized(),
                403 => Results.Forbid(),
                404 => Results.NotFound(new { detail = ex.Message }),
                409 => Results.Conflict(new { detail = ex.Message }),
                _ => Results.Problem(statusCode: ex.StatusCode)
            };
        }
    }
}
