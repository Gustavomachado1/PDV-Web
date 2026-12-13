using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Components.Authorization;

namespace PDV.Web.Autenticacao;

public sealed class IaConsultivaApiClient(
    IHttpClientFactory clientes,
    AuthenticationStateProvider estadoAutenticacao)
{
    public async Task<IaConsultivaRespostaDto> ConsultarAsync(string pergunta, CancellationToken ct = default)
    {
        using var request = await CriarRequisicaoAsync(HttpMethod.Post, "api/ia/consultar", new { pergunta }, ct);
        using var response = await clientes.CreateClient("PdvApi").SendAsync(request, ct);
        ValidarResposta(response);
        return await response.Content.ReadFromJsonAsync<IaConsultivaRespostaDto>(cancellationToken: ct)
            ?? new IaConsultivaRespostaDto("Nenhuma resposta retornada pelo assistente.", []);
    }

    public async Task EnviarFeedbackAsync(bool positivo, CancellationToken ct = default)
    {
        using var request = await CriarRequisicaoAsync(HttpMethod.Post, "api/ia/feedback", new { positivo }, ct);
        using var response = await clientes.CreateClient("PdvApi").SendAsync(request, ct);
        ValidarResposta(response);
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
            throw new UnauthorizedAccessException("Seu usuário não tem permissão para consultar o assistente.");
        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new InvalidOperationException("O serviço de IA consultiva não está disponível.");
        throw new HttpRequestException(MensagemErroHttp.Para(response.StatusCode), null, response.StatusCode);
    }
}

public sealed record IaConsultivaRespostaDto(string Resposta, IReadOnlyList<string> FontesConsultadas);
