using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Components.Authorization;

namespace PDV.Web.Autenticacao;

public sealed class PromocaoApiClient(
    IHttpClientFactory clientes,
    AuthenticationStateProvider estadoAutenticacao)
{
    public Task<IReadOnlyList<PromocaoDto>> ListarAsync(Guid? filialId, CancellationToken ct = default)
    {
        var query = filialId.HasValue && filialId != Guid.Empty ? $"?filialId={filialId.Value}" : "";
        return GetAsync<IReadOnlyList<PromocaoDto>>($"api/promocoes{query}", ct);
    }

    public Task<PromocaoDto> ObterAsync(Guid id, CancellationToken ct = default)
        => GetAsync<PromocaoDto>($"api/promocoes/{id}", ct);

    public Task<PromocaoDto> CriarAsync(SalvarPromocaoRequest request, CancellationToken ct = default)
        => SendAsync<PromocaoDto>(HttpMethod.Post, "api/promocoes", request, ct);

    public Task<PromocaoDto> AtualizarAsync(Guid id, SalvarPromocaoRequest request, CancellationToken ct = default)
        => SendAsync<PromocaoDto>(HttpMethod.Put, $"api/promocoes/{id}", request, ct);

    public async Task RemoverAsync(Guid id, CancellationToken ct = default)
    {
        using var request = await CriarRequisicaoAsync(HttpMethod.Delete, $"api/promocoes/{id}", null, ct);
        using var response = await clientes.CreateClient("PdvApi").SendAsync(request, ct);
        ValidarResposta(response);
    }

    private async Task<T> GetAsync<T>(string caminho, CancellationToken ct)
    {
        using var request = await CriarRequisicaoAsync(HttpMethod.Get, caminho, null, ct);
        using var response = await clientes.CreateClient("PdvApi").SendAsync(request, ct);
        ValidarResposta(response);
        return await response.Content.ReadFromJsonAsync<T>(cancellationToken: ct)
            ?? throw new InvalidOperationException("A API retornou uma resposta vazia.");
    }

    private async Task<T> SendAsync<T>(HttpMethod method, string caminho, object body, CancellationToken ct)
    {
        using var request = await CriarRequisicaoAsync(method, caminho, body, ct);
        using var response = await clientes.CreateClient("PdvApi").SendAsync(request, ct);
        ValidarResposta(response);
        return await response.Content.ReadFromJsonAsync<T>(cancellationToken: ct)
            ?? throw new InvalidOperationException("A API retornou uma resposta vazia.");
    }

    private async Task<HttpRequestMessage> CriarRequisicaoAsync(
        HttpMethod method, string caminho, object? body, CancellationToken ct)
    {
        var state = await estadoAutenticacao.GetAuthenticationStateAsync();
        var token = state.User.FindFirst("api_access_token")?.Value;
        if (string.IsNullOrWhiteSpace(token))
            throw new UnauthorizedAccessException("A sessão da API não está disponível. Entre novamente.");
        var request = new HttpRequestMessage(method, caminho);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null) request.Content = JsonContent.Create(body);
        return request;
    }

    private static void ValidarResposta(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode) return;
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new UnauthorizedAccessException("Seu usuário não tem permissão para gerenciar promoções.");
        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict or HttpStatusCode.NotFound)
            throw new InvalidOperationException(MensagemErroHttp.Para(response.StatusCode));
        throw new HttpRequestException(MensagemErroHttp.Para(response.StatusCode), null, response.StatusCode);
    }
}

public enum TipoDescontoPromocao
{
    Percentual = 1,
    ValorFixo = 2
}

public sealed record PromocaoDto(
    Guid Id,
    Guid? FilialId,
    string Nome,
    TipoDescontoPromocao TipoDesconto,
    decimal ValorDesconto,
    DateTime DataInicioUtc,
    DateTime DataFimUtc,
    bool Ativa,
    IReadOnlyList<Guid> ProdutoIds,
    IReadOnlyList<Guid> CategoriaIds);

public sealed record SalvarPromocaoRequest(
    Guid? FilialId,
    string Nome,
    TipoDescontoPromocao TipoDesconto,
    decimal ValorDesconto,
    DateTime DataInicioUtc,
    DateTime DataFimUtc,
    bool Ativa,
    IReadOnlyList<Guid>? ProdutoIds,
    IReadOnlyList<Guid>? CategoriaIds);
