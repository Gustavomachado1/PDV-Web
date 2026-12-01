using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Components.Authorization;

namespace PDV.Web.Autenticacao;

public sealed class ComercialApiClient(
    IHttpClientFactory clientes,
    AuthenticationStateProvider estadoAutenticacao)
{
    public Task<IReadOnlyList<FilialDto>> ListarFiliaisAsync(CancellationToken ct = default)
        => GetAsync<IReadOnlyList<FilialDto>>("api/comercial/filiais", ct);

    public Task<IReadOnlyList<ProdutoDto>> ListarProdutosAsync(Guid filialId, CancellationToken ct = default)
        => GetAsync<IReadOnlyList<ProdutoDto>>($"api/comercial/{filialId}/produtos", ct);

    public Task<ProdutoDto> AtualizarAsync(
        Guid filialId, Guid produtoId, AtualizarRequest request, CancellationToken ct = default)
        => SendAsync<ProdutoDto>(HttpMethod.Put,
            $"api/comercial/{filialId}/produtos/{produtoId}", request, ct);

    private async Task<T> GetAsync<T>(string caminho, CancellationToken ct)
    {
        using var request = await CriarRequisicaoAsync(HttpMethod.Get, caminho, null, ct);
        using var response = await clientes.CreateClient("PdvApi").SendAsync(request, ct);
        ValidarResposta(response);
        return await response.Content.ReadFromJsonAsync<T>(cancellationToken: ct)
            ?? throw new InvalidOperationException("A API retornou uma resposta vazia para as condições comerciais.");
    }

    private async Task<T> SendAsync<T>(HttpMethod method, string caminho, object body, CancellationToken ct)
    {
        using var request = await CriarRequisicaoAsync(method, caminho, body, ct);
        using var response = await clientes.CreateClient("PdvApi").SendAsync(request, ct);
        ValidarResposta(response);
        return await response.Content.ReadFromJsonAsync<T>(cancellationToken: ct)
            ?? throw new InvalidOperationException("A API retornou uma resposta vazia para as condições comerciais.");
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
            throw new UnauthorizedAccessException("Seu usuário não tem permissão para gerenciar condições comerciais.");
        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict or HttpStatusCode.NotFound)
            throw new InvalidOperationException(MensagemErroHttp.Para(response.StatusCode));
        throw new HttpRequestException(MensagemErroHttp.Para(response.StatusCode), null, response.StatusCode);
    }

    public sealed record FilialDto(Guid Id, string Codigo, string Nome);
    public sealed record ProdutoDto(
        Guid ProdutoId, string Descricao, string UnidadeMedida, int Status,
        decimal? CustoMedio, decimal? UltimoCustoAquisicao, decimal? MarkupPercentual,
        decimal? PrecoSugerido, decimal? PrecoVenda);
    public sealed record AtualizarRequest(
        decimal? CustoMedio, decimal? UltimoCustoAquisicao, decimal? MarkupPercentual, decimal? PrecoVenda);
}
