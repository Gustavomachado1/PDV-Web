using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Components.Authorization;

namespace PDV.Web.Autenticacao;

public sealed class CaixaApiClient(
    IHttpClientFactory clientes,
    AuthenticationStateProvider estadoAutenticacao)
{
    public Task<IReadOnlyList<FilialDto>> ListarFiliaisAsync(CancellationToken ct = default)
        => GetAsync<IReadOnlyList<FilialDto>>("api/caixas/filiais", ct);

    public Task<IReadOnlyList<CaixaDto>> ListarAsync(Guid filialId, CancellationToken ct = default)
        => GetAsync<IReadOnlyList<CaixaDto>>($"api/caixas/{filialId}", ct);

    public Task<ConfiguracaoPagamentoDto> ObterConfiguracaoPagamentoAsync(
        Guid filialId, CancellationToken ct = default)
        => GetAsync<ConfiguracaoPagamentoDto>($"api/caixas/{filialId}/pagamentos", ct);

    public Task<IReadOnlyList<FechamentoHistoricoDto>> ListarFechamentosAsync(Guid filialId, CancellationToken ct = default)
        => GetAsync<IReadOnlyList<FechamentoHistoricoDto>>($"api/caixas/{filialId}/fechamentos", ct);

    public Task<ConfiguracaoPagamentoDto> AtualizarConfiguracaoPagamentoAsync(
        Guid filialId, ConfigurarPagamentoRequest request, CancellationToken ct = default)
        => SendAsync<ConfiguracaoPagamentoDto>(HttpMethod.Put,
            $"api/caixas/{filialId}/pagamentos", request, ct);

    public Task<CaixaDto> CriarAsync(Guid filialId, CriarCaixaRequest request, CancellationToken ct = default)
        => SendAsync<CaixaDto>(HttpMethod.Post, $"api/caixas/{filialId}", request, ct);

    public Task<CaixaDto> AbrirAsync(Guid filialId, Guid caixaId, decimal valorInicial, CancellationToken ct = default)
        => SendAsync<CaixaDto>(HttpMethod.Post, $"api/caixas/{filialId}/{caixaId}/abrir", new AbrirCaixaRequest(valorInicial), ct);

    public Task<IReadOnlyList<MovimentacaoDto>> RegistrarMovimentacaoAsync(Guid filialId, Guid caixaId,
        MovimentacaoRequest request, CancellationToken ct = default)
        => SendAsync<IReadOnlyList<MovimentacaoDto>>(HttpMethod.Post,
            $"api/caixas/{filialId}/{caixaId}/movimentacoes", request, ct);

    public Task<FechamentoDto> FecharAsync(Guid filialId, Guid caixaId, FecharRequest request,
        CancellationToken ct = default)
        => SendAsync<FechamentoDto>(HttpMethod.Post, $"api/caixas/{filialId}/{caixaId}/fechar", request, ct);

    private async Task<T> GetAsync<T>(string caminho, CancellationToken ct)
    {
        using var request = await CriarRequisicaoAsync(HttpMethod.Get, caminho, null, ct);
        using var response = await clientes.CreateClient("PdvApi").SendAsync(request, ct);
        ValidarResposta(response);
        return await response.Content.ReadFromJsonAsync<T>(cancellationToken: ct)
            ?? throw new InvalidOperationException("A API retornou uma resposta vazia para os caixas.");
    }

    private async Task<T> SendAsync<T>(HttpMethod method, string caminho, object? body, CancellationToken ct)
    {
        using var request = await CriarRequisicaoAsync(method, caminho, body, ct);
        using var response = await clientes.CreateClient("PdvApi").SendAsync(request, ct);
        ValidarResposta(response);
        return await response.Content.ReadFromJsonAsync<T>(cancellationToken: ct)
            ?? throw new InvalidOperationException("A API retornou uma resposta vazia para os caixas.");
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
            throw new UnauthorizedAccessException("Seu usuário não tem permissão para operar os caixas.");
        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict or HttpStatusCode.NotFound)
            throw new InvalidOperationException(MensagemErroHttp.Para(response.StatusCode));
        throw new HttpRequestException(MensagemErroHttp.Para(response.StatusCode), null, response.StatusCode);
    }

    public sealed record FilialDto(Guid Id, string Codigo, string Nome, bool PodeAbrir, bool PodeConfigurar);
    public sealed record CaixaDto(
        Guid Id, string Codigo, string Nome, bool Aberto,
        Guid? OperadorId, string? OperadorNome, DateTime? AbertoEmUtc,
        bool PodeAbrir = false, bool PodeConfigurar = false,
        Guid? OperacaoId = null, decimal? ValorInicial = null, bool PodeFechar = false, bool PodeMovimentar = false);
    public sealed record AbrirCaixaRequest(decimal ValorInicial);
    public sealed record MovimentacaoRequest(int Tipo, decimal Valor, string Justificativa);
    public sealed record MovimentacaoDto(Guid Id, int Tipo, decimal Valor, string Justificativa, DateTime OcorridaEmUtc);
    public sealed record FecharRequest(decimal Dinheiro, decimal Pix, decimal Credito, decimal Debito, string? Justificativa);
    public sealed record FechamentoDto(Guid OperacaoId, DateTime EncerradoEmUtc,
        decimal DinheiroEsperado, decimal PixEsperado, decimal CreditoEsperado, decimal DebitoEsperado,
        decimal DinheiroDeclarado, decimal PixDeclarado, decimal CreditoDeclarado, decimal DebitoDeclarado,
        decimal DiferencaDinheiro, decimal DiferencaPix, decimal DiferencaCredito, decimal DiferencaDebito,
        string? Justificativa);
    public sealed record FechamentoHistoricoDto(Guid OperacaoId, Guid CaixaId, string CaixaCodigo, string CaixaNome,
        DateTime AbertoEmUtc, DateTime EncerradoEmUtc, string OperadorAbertura, string OperadorFechamento,
        decimal ValorInicial, decimal DinheiroEsperado, decimal PixEsperado, decimal CreditoEsperado, decimal DebitoEsperado,
        decimal DinheiroDeclarado, decimal PixDeclarado, decimal CreditoDeclarado, decimal DebitoDeclarado,
        decimal TotalSuprimentos, decimal TotalSangrias, string? Justificativa)
    {
        public decimal DiferencaDinheiro => DinheiroDeclarado - DinheiroEsperado;
        public decimal DiferencaPix => PixDeclarado - PixEsperado;
        public decimal DiferencaCredito => CreditoDeclarado - CreditoEsperado;
        public decimal DiferencaDebito => DebitoDeclarado - DebitoEsperado;
    }
    public sealed record CriarCaixaRequest(string Codigo, string Nome);
    public sealed record ConfiguracaoPagamentoDto(
        bool Configurado,
        bool? PermitePagamentoDividido,
        bool? ExigeRecebidoDinheiro,
        bool? ExigeRecebidoPix,
        bool? ExigeRecebidoCredito,
        bool? ExigeRecebidoDebito);
    public sealed record ConfigurarPagamentoRequest(
        bool? PermitePagamentoDividido,
        bool? ExigeRecebidoDinheiro,
        bool? ExigeRecebidoPix,
        bool? ExigeRecebidoCredito,
        bool? ExigeRecebidoDebito);
}
