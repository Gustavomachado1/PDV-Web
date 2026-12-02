using PDV.API.Servicos;

namespace PDV.API.Endpoints;

public static class DevolucaoEndpoints
{
    public static IEndpointRouteBuilder MapDevolucaoEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/devolucoes").RequireAuthorization();
        api.MapPut("/politica", async (AtualizarPoliticaDevolucaoRequest request, DevolucaoService s, CancellationToken ct) =>
            await Executar(() => s.SalvarPoliticaAsync(request, ct)));
        api.MapGet("/motivos", async (DevolucaoService s, CancellationToken ct) => await Executar(() => s.ListarMotivosAsync(ct)));
        api.MapPost("/motivos", async (MotivoDevolucaoRequest request, DevolucaoService s, CancellationToken ct) =>
            await Executar(() => s.SalvarMotivoAsync(request, ct)));
        api.MapPut("/motivos/{id:guid}", async (Guid id, MotivoDevolucaoRequest request, DevolucaoService s, CancellationToken ct) =>
            await Executar(() => s.SalvarMotivoAsync(request with { Id = id }, ct)));
        api.MapGet("/vendas/{vendaId:guid}", async (Guid vendaId, DevolucaoService s, CancellationToken ct) =>
            await Executar(() => s.ObterVendaAsync(vendaId, ct)));
        api.MapGet("/vendas/{vendaId:guid}/historico", async (Guid vendaId, DevolucaoService s, CancellationToken ct) =>
            await Executar(() => s.ListarHistoricoAsync(vendaId, ct)));
        api.MapPost("/vendas/{vendaId:guid}", async (Guid vendaId, RegistrarDevolucaoRequest request, DevolucaoService s, CancellationToken ct) =>
            await Executar(() => s.RegistrarAsync(vendaId, request, ct)));
        return endpoints;
    }
    private static async Task<IResult> Executar<T>(Func<Task<T>> action)
    {
        try { return Results.Ok(await action()); }
        catch (DevolucaoException e) { return e.StatusCode switch {
            400 => Results.ValidationProblem(new Dictionary<string,string[]> { ["devolucao"] = [e.Message] }),
            401 => Results.Unauthorized(), 403 => Results.Forbid(), 404 => Results.NotFound(new { detail = e.Message }),
            409 => Results.Conflict(new { detail = e.Message }), _ => Results.Problem(statusCode: e.StatusCode) }; }
    }
}
