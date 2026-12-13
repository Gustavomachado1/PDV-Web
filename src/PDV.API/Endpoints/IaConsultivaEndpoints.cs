using Microsoft.AspNetCore.Authorization;
using PDV.API.Servicos;

namespace PDV.API.Endpoints;

public static class IaConsultivaEndpoints
{
    public static IEndpointRouteBuilder MapIaConsultivaEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var grupo = endpoints.MapGroup("/api/ia").RequireAuthorization();

        grupo.MapPost("/consultar", async (IaConsultivaRequest request, IaConsultivaService servico, CancellationToken ct) =>
            Results.Ok(await servico.ConsultarAsync(request?.Pergunta, ct)));

        grupo.MapPost("/feedback", async (FeedbackIaRequest request, IaConsultivaService servico, CancellationToken ct) =>
        {
            await servico.RegistrarFeedbackAsync(request?.Positivo ?? true, ct);
            return Results.Ok(new { sucesso = true });
        });

        return endpoints;
    }
}
