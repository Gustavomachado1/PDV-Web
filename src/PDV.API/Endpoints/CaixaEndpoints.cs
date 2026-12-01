using Microsoft.EntityFrameworkCore;
using PDV.API.Servicos;

namespace PDV.API.Endpoints;

public static class CaixaEndpoints
{
    public static IEndpointRouteBuilder MapCaixaEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var grupo = endpoints.MapGroup("/api/caixas").RequireAuthorization();
        grupo.MapGet("/filiais", async (CaixaService caixas, CancellationToken ct) =>
            await ExecutarAsync(async () => Results.Ok(await caixas.ListarFiliaisAsync(ct))));
        grupo.MapGet("/{filialId:guid}", async (
            Guid filialId, CaixaService caixas, CancellationToken ct) =>
            await ExecutarAsync(async () => Results.Ok(await caixas.ListarAsync(filialId, ct))));
        grupo.MapGet("/{filialId:guid}/pagamentos", async (
            Guid filialId, CaixaService caixas, CancellationToken ct) =>
            await ExecutarAsync(async () =>
                Results.Ok(await caixas.ObterConfiguracaoPagamentoAsync(filialId, ct))));
        grupo.MapGet("/{filialId:guid}/fechamentos", async (
            Guid filialId, CaixaService caixas, CancellationToken ct) =>
            await ExecutarAsync(async () => Results.Ok(await caixas.ListarFechamentosAsync(filialId, ct))));
        grupo.MapPut("/{filialId:guid}/pagamentos", async (
            Guid filialId, ConfigurarPagamentoRequest request, CaixaService caixas, CancellationToken ct) =>
            await ExecutarAsync(async () =>
                Results.Ok(await caixas.AtualizarConfiguracaoPagamentoAsync(filialId, request, ct))));
        grupo.MapPost("/{filialId:guid}", async (
            Guid filialId, CriarCaixaRequest? request, CaixaService caixas, CancellationToken ct) =>
            await ExecutarAsync(async () => Results.Created(
                $"/api/caixas/{filialId}", await caixas.CriarAsync(filialId, request, ct))));
        grupo.MapPost("/{filialId:guid}/{caixaId:guid}/abrir", async (
            Guid filialId, Guid caixaId, AbrirCaixaRequest request, CaixaService caixas, CancellationToken ct) =>
            await ExecutarAsync(async () => Results.Ok(await caixas.AbrirAsync(filialId, caixaId, request.ValorInicial, ct))));
        grupo.MapPost("/{filialId:guid}/{caixaId:guid}/movimentacoes", async (
            Guid filialId, Guid caixaId, MovimentacaoCaixaRequest request, CaixaService caixas, CancellationToken ct) =>
            await ExecutarAsync(async () => Results.Ok(await caixas.RegistrarMovimentacaoAsync(filialId, caixaId, request, ct))));
        grupo.MapPost("/{filialId:guid}/{caixaId:guid}/fechar", async (
            Guid filialId, Guid caixaId, FecharCaixaRequest request, CaixaService caixas, CancellationToken ct) =>
            await ExecutarAsync(async () => Results.Ok(await caixas.FecharAsync(filialId, caixaId, request, ct))));
        return endpoints;
    }

    private static async Task<IResult> ExecutarAsync(Func<Task<IResult>> acao)
    {
        try { return await acao(); }
        catch (CaixaException ex)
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
        catch (DbUpdateException)
        {
            return Results.Conflict(new { detail = "O caixa foi alterado por outra operação. Atualize os dados e tente novamente." });
        }
    }
}
