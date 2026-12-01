using PDV.API.Servicos;

namespace PDV.API.Endpoints;

public static class RelatorioEndpoints
{
    public static IEndpointRouteBuilder MapRelatorioEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup("/api/relatorios").RequireAuthorization()
            .MapGet("/vendas", async (Guid filialId, DateTime deUtc, DateTime ateUtcExclusivo,
                RelatorioService relatorios, CancellationToken ct) =>
            {
                try
                {
                    return Results.Ok(await relatorios.VendasAsync(filialId, deUtc, ateUtcExclusivo, ct));
                }
                catch (PdvException ex)
                {
                    return ex.StatusCode switch
                    {
                        400 => Results.ValidationProblem(new Dictionary<string, string[]> { [ex.Campo] = [ex.Message] }),
                        401 => Results.Unauthorized(),
                        403 => Results.Forbid(),
                        404 => Results.NotFound(new { detail = ex.Message }),
                        _ => Results.Problem(statusCode: ex.StatusCode)
                    };
                }
            });
        return endpoints;
    }
}
