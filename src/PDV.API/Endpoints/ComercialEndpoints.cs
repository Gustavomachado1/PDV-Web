using Microsoft.EntityFrameworkCore;
using PDV.API.Servicos;

namespace PDV.API.Endpoints;

public static class ComercialEndpoints
{
    public static IEndpointRouteBuilder MapComercialEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var grupo = endpoints.MapGroup("/api/comercial").RequireAuthorization();
        grupo.MapGet("/filiais", async (ComercialService comercial, CancellationToken ct) =>
            await ExecutarAsync(async () => Results.Ok(await comercial.ListarFiliaisAsync(ct))));
        grupo.MapGet("/{filialId:guid}/produtos", async (
            Guid filialId, ComercialService comercial, CancellationToken ct) =>
            await ExecutarAsync(async () => Results.Ok(await comercial.ListarProdutosAsync(filialId, ct))));
        grupo.MapPut("/{filialId:guid}/produtos/{produtoId:guid}", async (
            Guid filialId, Guid produtoId, AtualizarCondicaoComercialRequest? request,
            ComercialService comercial, CancellationToken ct) =>
            await ExecutarAsync(async () => Results.Ok(await comercial.AtualizarAsync(filialId, produtoId, request, ct))));
        return endpoints;
    }

    private static async Task<IResult> ExecutarAsync(Func<Task<IResult>> acao)
    {
        try { return await acao(); }
        catch (ComercialException ex)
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
        catch (DbUpdateConcurrencyException)
        {
            return Results.Conflict(new { detail = "As condições comerciais foram alteradas. Atualize os dados e tente novamente." });
        }
    }
}
