using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Components.Authorization;

namespace PDV.Web.Autenticacao;

public sealed class PdvApiClient(
    IHttpClientFactory clientes,
    AuthenticationStateProvider estadoAutenticacao)
{
    public Task<IReadOnlyList<OperacaoDto>> ListarMinhasOperacoesAbertasAsync(CancellationToken ct = default)
        => GetAsync<IReadOnlyList<OperacaoDto>>("api/pdv/minhas-operacoes-abertas", ct);

    public Task<IReadOnlyList<ProdutoDto>> BuscarProdutosAsync(
        Guid caixaId, string busca, CancellationToken ct = default)
        => GetAsync<IReadOnlyList<ProdutoDto>>(
            $"api/pdv/caixas/{caixaId}/produtos?busca={Uri.EscapeDataString(busca)}", ct);

    public Task<CatalogoOfflinePaginaDto> ObterCatalogoOfflinePaginaAsync(
        Guid caixaId, Guid snapshotId, int pagina, CancellationToken ct = default)
        => GetAsync<CatalogoOfflinePaginaDto>(
            $"api/pdv/caixas/{caixaId}/catalogo-offline?snapshotId={snapshotId}&pagina={pagina}&tamanho=50", ct);

    public Task<AutorizacaoOfflineDto> EmitirAutorizacaoOfflineAsync(
        Guid caixaId, Guid snapshotId, CancellationToken ct = default)
        => SendAsync<AutorizacaoOfflineDto>(
            HttpMethod.Post, $"api/pdv/caixas/{caixaId}/autorizacao-offline",
            new EmitirAutorizacaoOfflineRequest(snapshotId), ct);

    public Task<AutorizacaoGerencialOfflineDto> EmitirAutorizacaoGerencialOfflineAsync(
        Guid caixaId, EmitirAutorizacaoGerencialOfflineRequest request, CancellationToken ct = default)
        => SendAsync<AutorizacaoGerencialOfflineDto>(
            HttpMethod.Post, $"api/pdv/caixas/{caixaId}/autorizacao-gerencial-offline", request, ct);

    public Task<VendaOfflineSincronizadaDto> SincronizarVendaOfflineAsync(
        Guid caixaId, PDV.Web.Client.Services.OfflineSaleQueueEntry venda, CancellationToken ct = default)
        => SendAsync<VendaOfflineSincronizadaDto>(
            HttpMethod.Post, $"api/pdv/caixas/{caixaId}/vendas-offline/sincronizar", venda, ct);

    public Task<VendaOfflineSincronizadaDto> ReconciliarVendaOfflineAsync(
        Guid caixaDestinoId, ReconciliarVendaOfflineRequest request, CancellationToken ct = default)
        => SendAsync<VendaOfflineSincronizadaDto>(
            HttpMethod.Post, $"api/pdv/caixas/{caixaDestinoId}/vendas-offline/reconciliar", request, ct);

    public Task<CarrinhoDto> ObterCarrinhoAsync(Guid caixaId, CancellationToken ct = default)
        => GetAsync<CarrinhoDto>($"api/pdv/caixas/{caixaId}/carrinho", ct);

    public Task<CarrinhoDto> AdicionarItemAsync(Guid caixaId, Guid produtoId, decimal quantidade = 1m,
        CancellationToken ct = default)
        => SendAsync<CarrinhoDto>(HttpMethod.Post, $"api/pdv/caixas/{caixaId}/carrinho/itens",
            new AdicionarItemRequest(produtoId, quantidade), ct);

    public Task<CarrinhoDto> AtualizarQuantidadeAsync(Guid caixaId, Guid itemId, decimal quantidade,
        CancellationToken ct = default)
        => SendAsync<CarrinhoDto>(HttpMethod.Put,
            $"api/pdv/caixas/{caixaId}/carrinho/itens/{itemId}",
            new AtualizarQuantidadeRequest(quantidade), ct);

    public Task<CarrinhoDto> RemoverItemAsync(Guid caixaId, Guid itemId, string? login,
        string? senha, string? justificativa, string? pin = null, CancellationToken ct = default)
        => SendAsync<CarrinhoDto>(HttpMethod.Post,
            $"api/pdv/caixas/{caixaId}/carrinho/itens/{itemId}/remover",
            new RemoverItemRequest(true, login, senha, justificativa, pin), ct);

    public Task SuspenderVendaAsync(Guid caixaId, CancellationToken ct = default)
        => SendAsync<bool>(HttpMethod.Post, $"api/pdv/caixas/{caixaId}/carrinho/suspender", new { }, ct);

    public Task CancelarVendaAsync(Guid caixaId, Guid vendaId, string justificativa,
        bool confirmouEstornoFinanceiro = false, CancellationToken ct = default)
        => SendAsync<object>(HttpMethod.Post, $"api/pdv/caixas/{caixaId}/vendas/{vendaId}/cancelar",
            new CancelarVendaRequest(justificativa, confirmouEstornoFinanceiro), ct);

    public Task<FinalizacaoDto> FinalizarVendaAsync(Guid caixaId, IReadOnlyList<PagamentoRequest> pagamentos,
        CancellationToken ct = default, Guid? clienteId = null, Guid? vendaId = null)
        => SendAsync<FinalizacaoDto>(HttpMethod.Post, $"api/pdv/caixas/{caixaId}/carrinho/finalizar",
            new FinalizarVendaRequest(pagamentos, clienteId, vendaId), ct);
    public Task<ValeTrocaConsultaDto> ConsultarValeTrocaAsync(
        Guid caixaId, string codigo, Guid? clienteId, CancellationToken ct = default)
        => GetAsync<ValeTrocaConsultaDto>(
            $"api/pdv/caixas/{caixaId}/vales-troca/consultar?codigo={Uri.EscapeDataString(codigo)}" +
            (clienteId is Guid id ? $"&clienteId={id}" : ""), ct);

    public Task<IReadOnlyList<VendaSuspensaDto>> ListarVendasSuspensasAsync(
        Guid caixaId, CancellationToken ct = default)
        => GetAsync<IReadOnlyList<VendaSuspensaDto>>($"api/pdv/caixas/{caixaId}/vendas-suspensas", ct);

    public Task<IReadOnlyList<VendaRecenteDto>> ListarVendasRecentesAsync(Guid caixaId, CancellationToken ct = default)
        => GetAsync<IReadOnlyList<VendaRecenteDto>>($"api/pdv/caixas/{caixaId}/vendas-recentes", ct);

    public Task<IReadOnlyList<ClienteDto>> ListarClientesAsync(string busca, CancellationToken ct = default)
        => GetAsync<IReadOnlyList<ClienteDto>>($"api/clientes?busca={Uri.EscapeDataString(busca)}", ct);
    public Task<UsuariosGestaoDto> ListarUsuariosAsync(string busca = "", CancellationToken ct = default)
        => GetAsync<UsuariosGestaoDto>($"api/usuarios?busca={Uri.EscapeDataString(busca)}", ct);
    public Task<UsuarioDto> SalvarUsuarioAsync(UsuarioRequest usuario, CancellationToken ct = default)
        => SendAsync<UsuarioDto>(usuario.Id is null ? HttpMethod.Post : HttpMethod.Put,
            usuario.Id is Guid id ? $"api/usuarios/{id}" : "api/usuarios", usuario, ct);
    public async Task RedefinirSenhaUsuarioAsync(Guid usuarioId, string senha, CancellationToken ct = default)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"api/usuarios/{usuarioId}/senha")
            { Content = JsonContent.Create(new RedefinirSenhaRequest(senha)) };
        await EnviarSemConteudoAsync(request, ct);
    }
    public async Task RedefinirPinUsuarioAsync(Guid usuarioId, string pin, CancellationToken ct = default)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"api/usuarios/{usuarioId}/pin")
            { Content = JsonContent.Create(new RedefinirPinRequest(pin)) };
        await EnviarSemConteudoAsync(request, ct);
    }
    public Task<PerfilUsuarioDto> SalvarPerfilAsync(PerfilRequest perfil, CancellationToken ct = default)
        => SendAsync<PerfilUsuarioDto>(perfil.Id is null ? HttpMethod.Post : HttpMethod.Put,
            perfil.Id is Guid id ? $"api/usuarios/perfis/{id}" : "api/usuarios/perfis", perfil, ct);
    public Task<ClienteDto> SalvarClienteAsync(ClienteRequest cliente, CancellationToken ct = default)
        => SendAsync<ClienteDto>(cliente.Id is null ? HttpMethod.Post : HttpMethod.Put,
            cliente.Id is Guid id ? $"api/clientes/{id}" : "api/clientes", cliente, ct);
    public Task<IReadOnlyList<CompraClienteDto>> HistoricoClienteAsync(Guid id, CancellationToken ct = default)
        => GetAsync<IReadOnlyList<CompraClienteDto>>($"api/clientes/{id}/historico", ct);
    public Task<DevolucaoVendaDto> ObterVendaParaDevolucaoAsync(Guid id, CancellationToken ct = default)
        => GetAsync<DevolucaoVendaDto>($"api/devolucoes/vendas/{id}", ct);
    public Task<HistoricoDevolucoesVendaDto> HistoricoDevolucoesAsync(Guid vendaId, CancellationToken ct = default)
        => GetAsync<HistoricoDevolucoesVendaDto>($"api/devolucoes/vendas/{vendaId}/historico", ct);
    public Task<DevolucaoConcluidaDto> RegistrarDevolucaoAsync(Guid id, Guid motivoId, Guid operacaoCaixaId,
        IReadOnlyList<ItemDevolucaoRequest> itens, bool confirmou, string? justificativaForaDoPrazo,
        bool gerarCreditoCliente = false, bool gerarValeTroca = false, CancellationToken ct = default)
        => SendAsync<DevolucaoConcluidaDto>(HttpMethod.Post, $"api/devolucoes/vendas/{id}",
            new RegistrarDevolucaoRequest(motivoId, operacaoCaixaId, itens, confirmou,
                justificativaForaDoPrazo, gerarCreditoCliente, gerarValeTroca), ct);
    public Task<MotivosDevolucaoDto> ListarMotivosDevolucaoAsync(CancellationToken ct = default)
        => GetAsync<MotivosDevolucaoDto>("api/devolucoes/motivos", ct);
    public Task<MotivoDevolucaoDto> SalvarMotivoDevolucaoAsync(MotivoDevolucaoRequest request, CancellationToken ct = default)
        => SendAsync<MotivoDevolucaoDto>(request.Id is null ? HttpMethod.Post : HttpMethod.Put,
            request.Id is Guid id ? $"api/devolucoes/motivos/{id}" : "api/devolucoes/motivos", request, ct);
    public Task SalvarPoliticaDevolucaoAsync(
        int prazoDias, bool permiteForaDoPrazo, bool permiteAposFechamento,
        int validadeValeTrocaDias, bool permiteUsoParcialValeTroca,
        int limiteValesTrocaPorVenda, CancellationToken ct = default)
        => SendAsync<object>(HttpMethod.Put, "api/devolucoes/politica",
            new AtualizarPoliticaDevolucaoRequest(prazoDias, permiteForaDoPrazo,
                permiteAposFechamento, validadeValeTrocaDias,
                permiteUsoParcialValeTroca, limiteValesTrocaPorVenda), ct);

    public Task<CarrinhoDto> RetomarVendaAsync(Guid caixaId, Guid vendaId, string? login,
        string? senha, string? pin = null, CancellationToken ct = default)
        => SendAsync<CarrinhoDto>(HttpMethod.Post,
            $"api/pdv/caixas/{caixaId}/vendas-suspensas/{vendaId}/retomar",
            new RetomarVendaRequest(login, senha, pin), ct);

    private async Task<T> GetAsync<T>(string caminho, CancellationToken ct)
        => await EnviarAsync<T>(new HttpRequestMessage(HttpMethod.Get, caminho), ct);

    private async Task<T> SendAsync<T>(HttpMethod method, string caminho, object conteudo, CancellationToken ct)
    {
        var request = new HttpRequestMessage(method, caminho) { Content = JsonContent.Create(conteudo) };
        return await EnviarAsync<T>(request, ct);
    }

    private async Task<T> EnviarAsync<T>(HttpRequestMessage request, CancellationToken ct)
    {
        var state = await estadoAutenticacao.GetAuthenticationStateAsync();
        var token = state.User.FindFirst("api_access_token")?.Value;
        if (string.IsNullOrWhiteSpace(token))
            throw new UnauthorizedAccessException("A sessão da API não está disponível. Entre novamente.");

        using (request)
        {
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await clientes.CreateClient("PdvApi").SendAsync(request, ct);
        if (response.IsSuccessStatusCode)
            return await response.Content.ReadFromJsonAsync<T>(cancellationToken: ct)
                ?? throw new InvalidOperationException("A API retornou uma resposta vazia para a frente de caixa.");
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new UnauthorizedAccessException("Seu usuário não tem autorização para esta operação.");
        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict or HttpStatusCode.NotFound)
            throw new InvalidOperationException(MensagemErroHttp.Para(response.StatusCode));
        throw new HttpRequestException(MensagemErroHttp.Para(response.StatusCode), null, response.StatusCode);
        }
    }

    private async Task EnviarSemConteudoAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var state = await estadoAutenticacao.GetAuthenticationStateAsync();
        var token = state.User.FindFirst("api_access_token")?.Value;
        if (string.IsNullOrWhiteSpace(token))
            throw new UnauthorizedAccessException("A sessão da API não está disponível. Entre novamente.");

        using (request)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await clientes.CreateClient("PdvApi").SendAsync(request, ct);
            if (response.IsSuccessStatusCode)
                return;
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                throw new UnauthorizedAccessException("Seu usuário não tem autorização para esta operação.");
            if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict or HttpStatusCode.NotFound)
                throw new InvalidOperationException(MensagemErroHttp.Para(response.StatusCode));
            throw new HttpRequestException(MensagemErroHttp.Para(response.StatusCode), null, response.StatusCode);
        }
    }

    public sealed record OperacaoDto(
        Guid OperacaoId, Guid CaixaId, string CaixaCodigo, string CaixaNome,
        Guid FilialId, string FilialCodigo, string FilialNome, DateTime AbertoEmUtc, bool PodeCancelar = false);
    public sealed record ProdutoDto(
        Guid ProdutoId, string Descricao, string UnidadeMedida,
        bool Pesavel, int PrecisaoQuantidade, bool Cortesia,
        decimal? PrecoVenda, bool EstoqueConfigurado, decimal QuantidadeEstoque, bool Disponivel,
        string? ConcessaoProdutoOffline = null);
    public sealed record CatalogoOfflinePaginaDto(
        IReadOnlyList<ProdutoDto> Produtos, int Pagina, bool TemMais, DateTime GeradoEmUtc);
    public sealed record AutorizacaoOfflineDto(
        Guid Id, Guid EmpresaId, Guid FilialId, Guid CaixaId, Guid OperacaoId,
        Guid OperadorId, Guid SnapshotId, DateTime EmitidaEmUtc, DateTime ExpiraEmUtc,
        int LimiteVendas, decimal LimiteValorTotal, IReadOnlyList<int> FormasPagamento,
        bool PermitePagamentoDividido, bool ExigeRecebidoDinheiro,
        bool ExigeRecebidoCredito, bool ExigeRecebidoDebito, string ConcessaoProtegida,
        AutorizacaoGerencialOfflineDto? AutorizacaoGerencialOffline = null);
    public sealed record EmitirAutorizacaoOfflineRequest(Guid SnapshotId);
    public sealed record AutorizacaoGerencialOfflineDto(
        Guid Id, Guid AutorizacaoOfflineId, Guid AutorizadorId,
        DateTime EmitidaEmUtc, DateTime ExpiraEmUtc, int LimiteVendasAdicionais,
        decimal LimiteValorAdicional, string ConcessaoProtegida);
    public sealed record EmitirAutorizacaoGerencialOfflineRequest(
        Guid AutorizacaoOfflineId, Guid SnapshotId, string ConcessaoProtegida,
        string Login, string? Pin, string? Senha);
    public sealed record VendaOfflineSincronizadaDto(
        Guid VendaId, DateTime SincronizadaEmUtc, decimal Total,
        IReadOnlyList<DivergenciaPrecoOfflineDto> DivergenciasPreco,
        IReadOnlyList<EstoqueNegativoOfflineDto> EstoquesNegativos);
    public sealed record ReconciliarVendaOfflineRequest(
        PDV.Web.Client.Services.OfflineSaleQueueEntry Venda,
        Guid OperacaoDestinoId,
        string Login,
        string? Pin,
        string? Senha,
        string Justificativa);
    public sealed record DivergenciaPrecoOfflineDto(
        Guid ProdutoId, decimal PrecoOffline, decimal? PrecoAtual, decimal Quantidade);
    public sealed record EstoqueNegativoOfflineDto(
        Guid ProdutoId, decimal QuantidadeVendida, decimal SaldoAnterior, decimal SaldoResultante);
    public sealed record AdicionarItemRequest(Guid ProdutoId, decimal Quantidade = 1m);
    public sealed record AtualizarQuantidadeRequest(decimal Quantidade);
    public sealed record RemoverItemRequest(
        bool Confirmado, string? Login, string? Senha, string? Justificativa, string? Pin = null);
    public sealed record CarrinhoDto(Guid? VendaId, IReadOnlyList<ItemCarrinhoDto> Itens, decimal Total);
    public sealed record ItemCarrinhoDto(Guid ItemId, Guid ProdutoId, string Descricao,
        string UnidadeMedida, decimal Quantidade, decimal PrecoUnitario, decimal Subtotal, bool Removido,
        bool Pesavel, int PrecisaoQuantidade, bool Cortesia);
    public sealed record VendaSuspensaDto(
        Guid VendaId, DateTime IniciadaEmUtc, DateTime? SuspensaEmUtc, int QuantidadeItens, decimal Total);
    public sealed record VendaRecenteDto(Guid VendaId, int Status, DateTime? OperadaEmUtc,
        decimal Total, decimal QuantidadeItens, bool PodeCancelar, string? JustificativaCancelamento);
    public sealed record RetomarVendaRequest(string? Login, string? Senha, string? Pin = null);
    public sealed record CancelarVendaRequest(string Justificativa, bool ConfirmouEstornoFinanceiro);
    public sealed record PagamentoRequest(int Forma, decimal Valor, decimal? ValorRecebido, string? CodigoValeTroca = null);
    public sealed record FinalizarVendaRequest(
        IReadOnlyList<PagamentoRequest> Pagamentos, Guid? ClienteId = null, Guid? VendaId = null);
    public sealed record ClienteRequest(Guid? Id, string Nome, string? Documento, string? Telefone, string? Email, bool Ativo = true);
    public sealed record ClienteDto(Guid Id, string Nome, string? Documento, string? Telefone, string? Email,
        decimal SaldoCredito, bool Ativo);
    public sealed record CompraClienteDto(Guid VendaId, DateTime? FinalizadaEmUtc, int Status, decimal Total);
    public sealed record UsuarioRequest(
        Guid? Id, string Nome, string Login, string? Email, string? Senha,
        Guid PerfilId, IReadOnlyList<Guid> FiliaisIds, int Status = 1, string? Pin = null);
    public sealed record PerfilRequest(Guid? Id, string Nome, int Tipo, IReadOnlyList<Guid> PermissoesIds);
    public sealed record RedefinirSenhaRequest(string Senha);
    public sealed record RedefinirPinRequest(string Pin);
    public sealed record UsuarioDto(
        Guid Id, string Nome, string Login, string? Email, int Status, Guid PerfilId,
        string PerfilNome, int TipoPerfil, IReadOnlyList<FilialUsuarioDto> Filiais);
    public sealed record PerfilUsuarioDto(Guid Id, string Nome, int Tipo, IReadOnlyList<Guid> PermissoesIds);
    public sealed record PermissaoUsuarioDto(Guid Id, string Codigo, string Descricao);
    public sealed record FilialUsuarioDto(Guid Id, string Codigo, string Nome, bool Ativa);
    public sealed record UsuariosGestaoDto(
        IReadOnlyList<UsuarioDto> Usuarios,
        IReadOnlyList<PerfilUsuarioDto> Perfis,
        IReadOnlyList<FilialUsuarioDto> Filiais,
        IReadOnlyList<PermissaoUsuarioDto> Permissoes);
    public sealed record DevolucaoVendaDto(Guid VendaId, DateTime FinalizadaEmUtc, Guid FilialId,
        Guid OperacaoCaixaOriginalId, bool CaixaOriginalAberto, bool PermiteAposFechamento,
        IReadOnlyList<ItemDevolucaoDto> Itens, bool ForaDoPrazo, bool PodeAutorizarForaDoPrazo);
    public sealed record ItemDevolucaoDto(Guid ItemVendaId, string Descricao, string Unidade, decimal Vendida, decimal JaDevolvida, decimal PrecoUnitario);
    public sealed record ItemDevolucaoRequest(Guid ItemVendaId, decimal Quantidade, int Destino);
    public sealed record RegistrarDevolucaoRequest(Guid MotivoDevolucaoId, Guid OperacaoCaixaId,
        IReadOnlyList<ItemDevolucaoRequest> Itens, bool ConfirmouEstornoFinanceiro,
        string? JustificativaForaDoPrazo, bool GerarCreditoCliente = false, bool GerarValeTroca = false);
    public sealed record DevolucaoConcluidaDto(
        Guid DevolucaoId, decimal Total, DateTime DevolvidaEmUtc,
        string? CodigoValeTroca = null, DateTime? ValeTrocaValidoAteUtc = null);
    public sealed record ValeTrocaConsultaDto(
        Guid ValeTrocaId, string Codigo, decimal Saldo, DateTime EmitidoEmUtc,
        DateTime ValidoAteUtc, int Situacao, Guid? ClienteId);
    public sealed record HistoricoDevolucoesVendaDto(
        Guid VendaId, Guid FilialId, IReadOnlyList<RegistroHistoricoDevolucaoDto> Devolucoes);
    public sealed record RegistroHistoricoDevolucaoDto(
        Guid DevolucaoId, Guid OperacaoCaixaId, string CaixaCodigo, string CaixaNome,
        Guid UsuarioId, string? UsuarioNome, string Motivo,
        DateTime DevolvidaEmUtc, bool ForaDoPrazo, string? JustificativaForaDoPrazo,
        decimal Total, IReadOnlyList<ItemHistoricoDevolucaoDto> Itens,
        IReadOnlyList<PagamentoHistoricoDevolucaoDto> Pagamentos);
    public sealed record ItemHistoricoDevolucaoDto(
        Guid ProdutoId, string Descricao, decimal Quantidade, decimal PrecoUnitario,
        decimal Subtotal, int Destino);
    public sealed record PagamentoHistoricoDevolucaoDto(int Forma, decimal Valor);
    public sealed record MotivoDevolucaoDto(Guid Id, string Nome, bool Padrao, bool Ativo);
    public sealed record MotivosDevolucaoDto(IReadOnlyList<MotivoDevolucaoDto> Motivos, bool PodeGerenciar,
        int PrazoDias, bool PermiteForaDoPrazo, bool PermiteAposFechamento,
        int ValidadeValeTrocaDias, bool PermiteUsoParcialValeTroca,
        int LimiteValesTrocaPorVenda, bool PodeGerenciarPolitica);
    public sealed record AtualizarPoliticaDevolucaoRequest(
        int PrazoDias, bool PermiteForaDoPrazo, bool PermiteAposFechamento,
        int ValidadeValeTrocaDias, bool PermiteUsoParcialValeTroca,
        int LimiteValesTrocaPorVenda);
    public sealed record MotivoDevolucaoRequest(Guid? Id, string Nome, bool Ativo = true);
    public sealed record FinalizacaoDto(Guid VendaId, DateTime FinalizadaEmUtc, decimal Total, decimal Troco,
        IReadOnlyList<ItemComprovanteDto> Itens, IReadOnlyList<PagamentoComprovanteDto> Pagamentos,
        IReadOnlyList<ValeTrocaEmitidoDto> ValesTrocaEmitidos);
    public sealed record ValeTrocaEmitidoDto(string Codigo, Guid ValeTrocaId);
    public sealed record ItemComprovanteDto(string Descricao, string UnidadeMedida,
        decimal Quantidade, decimal PrecoUnitario, decimal Subtotal);
    public sealed record PagamentoComprovanteDto(int Forma, decimal Valor, decimal? ValorRecebido);
}
