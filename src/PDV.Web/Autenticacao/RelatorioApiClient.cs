using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Components.Authorization;

namespace PDV.Web.Autenticacao;

public sealed class RelatorioApiClient(
    IHttpClientFactory clientes,
    AuthenticationStateProvider estadoAutenticacao)
{
    public async Task<RelatorioVendasDto> ConsultarVendasAsync(Guid filialId, DateTime deUtc,
        DateTime ateUtcExclusivo, CancellationToken ct = default)
    {
        var state = await estadoAutenticacao.GetAuthenticationStateAsync();
        var token = state.User.FindFirst("api_access_token")?.Value;
        if (string.IsNullOrWhiteSpace(token))
            throw new UnauthorizedAccessException("A sessão da API não está disponível. Entre novamente.");
        var caminho = $"api/relatorios/vendas?filialId={filialId}&deUtc={Uri.EscapeDataString(deUtc.ToString("O"))}" +
            $"&ateUtcExclusivo={Uri.EscapeDataString(ateUtcExclusivo.ToString("O"))}";
        using var request = new HttpRequestMessage(HttpMethod.Get, caminho);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await clientes.CreateClient("PdvApi").SendAsync(request, ct);
        if (response.IsSuccessStatusCode)
            return await response.Content.ReadFromJsonAsync<RelatorioVendasDto>(cancellationToken: ct)
                ?? throw new InvalidOperationException("A API retornou uma resposta vazia para o relatório.");
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new UnauthorizedAccessException("Seu usuário não tem permissão para consultar relatórios.");
        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict or HttpStatusCode.NotFound)
            throw new InvalidOperationException(MensagemErroHttp.Para(response.StatusCode));
        throw new HttpRequestException(MensagemErroHttp.Para(response.StatusCode), null, response.StatusCode);
    }

    public sealed record RelatorioVendasDto(DateTime DeUtc, DateTime AteUtcExclusivo,
        int QuantidadeVendas, decimal TotalVendido,
        IReadOnlyList<VendasPorOperadorDto> PorOperador,
        IReadOnlyList<ProdutoVendidoDto> Produtos,
        IReadOnlyList<TotalPorPagamentoDto> PorFormaPagamento);
    public sealed record VendasPorOperadorDto(Guid OperadorId, string Operador, int QuantidadeVendas, decimal Total);
    public sealed record ProdutoVendidoDto(Guid ProdutoId, string Descricao, string UnidadeMedida, decimal Quantidade, decimal Total);
    public sealed record TotalPorPagamentoDto(int Forma, decimal Total);
}
