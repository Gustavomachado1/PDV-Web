using Microsoft.EntityFrameworkCore;
using PDV.API.Servicos;

namespace PDV.API.Endpoints;

public static class PromocaoEndpoints
{
    public static IEndpointRouteBuilder MapPromocaoEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var grupo = endpoints.MapGroup("/api/promocoes").RequireAuthorization();

        grupo.MapGet("", async (Guid? filialId, PromocaoService servico, CancellationToken ct) =>
            await ExecutarAsync(async () => Results.Ok(await servico.ListarAsync(filialId, ct))));

        grupo.MapGet("/{id:guid}", async (Guid id, PromocaoService servico, CancellationToken ct) =>
            await ExecutarAsync(async () => Results.Ok(await servico.ObterAsync(id, ct))));

        grupo.MapPost("", async (SalvarPromocaoRequest request, PromocaoService servico, CancellationToken ct) =>
            await ExecutarAsync(async () =>
            {
                var criada = await servico.CriarAsync(request, ct);
                return Results.Created($"/api/promocoes/{criada.Id}", criada);
            }));

        grupo.MapPut("/{id:guid}", async (Guid id, SalvarPromocaoRequest request, PromocaoService servico, CancellationToken ct) =>
            await ExecutarAsync(async () => Results.Ok(await servico.AtualizarAsync(id, request, ct))));

        grupo.MapDelete("/{id:guid}", async (Guid id, PromocaoService servico, CancellationToken ct) =>
            await ExecutarAsync(async () =>
            {
                await servico.RemoverAsync(id, ct);
                return Results.NoContent();
            }));

        return endpoints;
    }

    private static async Task<IResult> ExecutarAsync(Func<Task<IResult>> acao)
    {
        try { return await acao(); }
        catch (PromocaoException ex)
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
            return Results.Conflict(new { detail = "A promoção foi alterada. Atualize os dados e tente novamente." });
        }
    }
}
