using PDV.API.Servicos;

namespace PDV.API.Endpoints;

public static class UsuarioEndpoints
{
    public static IEndpointRouteBuilder MapUsuarioEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/usuarios").RequireAuthorization();
        api.MapGet("", async (string? busca, UsuarioService s, CancellationToken ct) =>
            await Executar(() => s.ListarAsync(busca, ct)));
        api.MapPost("", async (UsuarioRequest? request, UsuarioService s, CancellationToken ct) =>
            await Executar(() => s.SalvarAsync(request, ct)));
        api.MapPut("/{id:guid}", async (Guid id, UsuarioRequest? request, UsuarioService s, CancellationToken ct) =>
            await Executar(() => s.SalvarAsync(request is null ? null : request with { Id = id }, ct)));
        api.MapPost("/{id:guid}/senha", async (Guid id, RedefinirSenhaRequest? request, UsuarioService s, CancellationToken ct) =>
            await ExecutarSemConteudo(() => s.RedefinirSenhaAsync(id, request, ct)));
        api.MapPost("/{id:guid}/pin", async (Guid id, RedefinirPinRequest? request, UsuarioService s, CancellationToken ct) =>
            await ExecutarSemConteudo(() => s.RedefinirPinAsync(id, request, ct)));
        api.MapPost("/perfis", async (PerfilRequest? request, UsuarioService s, CancellationToken ct) =>
            await Executar(() => s.SalvarPerfilAsync(request, ct)));
        api.MapPut("/perfis/{id:guid}", async (Guid id, PerfilRequest? request, UsuarioService s, CancellationToken ct) =>
            await Executar(() => s.SalvarPerfilAsync(request is null ? null : request with { Id = id }, ct)));
        return endpoints;
    }

    private static async Task<IResult> Executar<T>(Func<Task<T>> action)
    {
        try { return Results.Ok(await action()); }
        catch (UsuarioException e) { return e.StatusCode switch {
            400 => Results.ValidationProblem(new Dictionary<string, string[]> { [e.Campo] = [e.Message] }),
            401 => Results.Unauthorized(), 403 => Results.Forbid(),
            404 => Results.NotFound(new { detail = e.Message }),
            409 => Results.Conflict(new { detail = e.Message }),
            _ => Results.Problem(statusCode: e.StatusCode)
        }; }
    }

    private static async Task<IResult> ExecutarSemConteudo(Func<Task> action)
    {
        try
        {
            await action();
            return Results.NoContent();
        }
        catch (UsuarioException e)
        {
            return e.StatusCode switch
            {
                400 => Results.ValidationProblem(new Dictionary<string, string[]> { [e.Campo] = [e.Message] }),
                401 => Results.Unauthorized(),
                403 => Results.Forbid(),
                404 => Results.NotFound(new { detail = e.Message }),
                409 => Results.Conflict(new { detail = e.Message }),
                _ => Results.Problem(statusCode: e.StatusCode)
            };
        }
    }
}
