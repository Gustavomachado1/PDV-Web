using PDV.API.Servicos;

namespace PDV.API.Endpoints;

public static class ClienteEndpoints
{
    public static IEndpointRouteBuilder MapClienteEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/clientes").RequireAuthorization();
        api.MapGet("", async (string? busca, ClienteService s, CancellationToken ct) => await Executar(() => s.ListarAsync(busca, ct)));
        api.MapPost("", async (ClienteRequest request, ClienteService s, CancellationToken ct) => await Executar(() => s.SalvarAsync(request, ct)));
        api.MapPut("/{id:guid}", async (Guid id, ClienteRequest request, ClienteService s, CancellationToken ct) =>
            await Executar(() => s.SalvarAsync(request with { Id = id }, ct)));
        api.MapGet("/{id:guid}/historico", async (Guid id, ClienteService s, CancellationToken ct) => await Executar(() => s.HistoricoAsync(id, ct)));
        return endpoints;
    }
    private static async Task<IResult> Executar<T>(Func<Task<T>> action)
    {
        try { return Results.Ok(await action()); }
        catch (ClienteException e) { return e.StatusCode switch {
            400 => Results.ValidationProblem(new Dictionary<string,string[]> { [e.Campo] = [e.Message] }),
            401 => Results.Unauthorized(), 403 => Results.Forbid(), 404 => Results.NotFound(new { detail = e.Message }),
            409 => Results.Conflict(new { detail = e.Message }), _ => Results.Problem(statusCode:e.StatusCode) }; }
    }
}
