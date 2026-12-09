using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Abstractions;
using PDV.API.Servicos;
using PDV.Application;
using PDV.Domain;
using PDV.Infrastructure;
using Xunit;

namespace PDV.API.Tests;

public class PdvServiceTests
{
    [Fact]
    public async Task PesquisaPorCodigoDeBarrasRetornaPrecoEEstoqueDaFilialAberta()
    {
        await using var contexto = await CriarContextoAsync(comCaixaAberto: true);
        var produto = await CriarProdutoAsync(contexto.Db, StatusProduto.Ativo, "7890012345678");
        contexto.Db.CondicoesComerciaisProdutos.Add(new CondicaoComercialProduto
        {
            EmpresaId = contexto.Empresa.Id,
            FilialId = contexto.Filial.Id,
            ProdutoId = produto.Id,
            PrecoVenda = 12.50m
        });
        contexto.Db.SaldosEstoque.Add(new SaldoEstoque
        {
            EmpresaId = contexto.Empresa.Id,
            FilialId = contexto.Filial.Id,
            ProdutoId = produto.Id,
            Quantidade = 4,
            Disponivel = true
        });
        await contexto.Db.SaveChangesAsync();

        var resultado = await contexto.Pdv.BuscarProdutosAsync(
            contexto.Caixa.Id, "7890012345678", CancellationToken.None);

        var encontrado = Assert.Single(resultado);
        Assert.Equal(produto.Id, encontrado.ProdutoId);
        Assert.Equal(12.50m, encontrado.PrecoVenda);
        Assert.True(encontrado.EstoqueConfigurado);
        Assert.Equal(4, encontrado.QuantidadeEstoque);
        Assert.True(encontrado.Disponivel);
    }

    [Fact]
    public async Task PesquisaSemCaixaAbertoFalhaDeFormaSegura()
    {
        await using var contexto = await CriarContextoAsync(comCaixaAberto: false);

        var erro = await Assert.ThrowsAsync<PdvException>(() =>
            contexto.Pdv.BuscarProdutosAsync(contexto.Caixa.Id, "arroz", CancellationToken.None));

        Assert.Equal(409, erro.StatusCode);
    }

    [Fact]
    public async Task CatalogoOfflineRetornaPaginasComPrecoEEstoqueDaFilialAberta()
    {
        await using var contexto = await CriarContextoAsync(comCaixaAberto: true);
        var primeiro = await CriarProdutoAsync(contexto.Db, StatusProduto.Ativo, "7890000000001");
        primeiro.Descricao = "Arroz";
        var segundo = await CriarProdutoAsync(contexto.Db, StatusProduto.Ativo, "7890000000002");
        segundo.Descricao = "Feijão";
        contexto.Db.CondicoesComerciaisProdutos.Add(new CondicaoComercialProduto
        {
            EmpresaId = contexto.Empresa.Id,
            FilialId = contexto.Filial.Id,
            ProdutoId = primeiro.Id,
            PrecoVenda = 8.75m
        });
        contexto.Db.SaldosEstoque.Add(new SaldoEstoque
        {
            EmpresaId = contexto.Empresa.Id,
            FilialId = contexto.Filial.Id,
            ProdutoId = primeiro.Id,
            Quantidade = 12,
            Disponivel = true
        });
        await contexto.Db.SaveChangesAsync();

        var snapshotId = Guid.NewGuid();
        var paginaUm = await contexto.Pdv.ObterCatalogoOfflinePaginaAsync(
            contexto.Caixa.Id, snapshotId, 1, 1, CancellationToken.None);
        var paginaDois = await contexto.Pdv.ObterCatalogoOfflinePaginaAsync(
            contexto.Caixa.Id, snapshotId, 2, 1, CancellationToken.None);

        var produtoPaginaUm = Assert.Single(paginaUm.Produtos);
        Assert.Equal(primeiro.Id, produtoPaginaUm.ProdutoId);
        Assert.Equal(8.75m, produtoPaginaUm.PrecoVenda);
        Assert.True(produtoPaginaUm.EstoqueConfigurado);
        Assert.Equal(12, produtoPaginaUm.QuantidadeEstoque);
        Assert.False(string.IsNullOrWhiteSpace(produtoPaginaUm.ConcessaoProdutoOffline));
        Assert.True(paginaUm.TemMais);
        Assert.Equal(2, paginaDois.Pagina);
        Assert.False(paginaDois.TemMais);
        Assert.Equal(segundo.Id, Assert.Single(paginaDois.Produtos).ProdutoId);
    }

    [Fact]
    public async Task EmiteAutorizacaoOfflineProtegidaVinculadaAoCaixaEOperador()
    {
        await using var contexto = await CriarContextoAsync(comCaixaAberto: true);

        var snapshotId = Guid.NewGuid();
        var autorizacao = await contexto.Pdv.EmitirAutorizacaoOfflineAsync(
            contexto.Caixa.Id, snapshotId, CancellationToken.None);

        Assert.Equal(contexto.Empresa.Id, autorizacao.EmpresaId);
        Assert.Equal(contexto.Filial.Id, autorizacao.FilialId);
        Assert.Equal(contexto.Caixa.Id, autorizacao.CaixaId);
        Assert.Equal(snapshotId, autorizacao.SnapshotId);
        Assert.Equal(20, autorizacao.LimiteVendas);
        Assert.Equal(2000m, autorizacao.LimiteValorTotal);
        Assert.Equal(
            new[] { FormaPagamento.Dinheiro, FormaPagamento.Credito, FormaPagamento.Debito },
            autorizacao.FormasPagamento);
        Assert.Equal(TimeSpan.FromHours(8), autorizacao.ExpiraEmUtc - autorizacao.EmitidaEmUtc);
    }

    [Fact]
    public async Task NaoEmiteAutorizacaoOfflineSemOperacaoAberta()
    {
        await using var contexto = await CriarContextoAsync(comCaixaAberto: false);

        var erro = await Assert.ThrowsAsync<PdvException>(() =>
            contexto.Pdv.EmitirAutorizacaoOfflineAsync(
                contexto.Caixa.Id, Guid.NewGuid(), CancellationToken.None));

        Assert.Equal(409, erro.StatusCode);
    }

    [Fact]
    public async Task EmiteExcecaoGerencialOfflineProtegidaSomenteComPermissaoEOutroUsuario()
    {
        await using var contexto = await CriarContextoAsync(comCaixaAberto: true);
        var gerente = await CriarGerenteOfflineAsync(contexto, comPermissao: true);
        var snapshotId = Guid.NewGuid();
        var autorizacao = await contexto.Pdv.EmitirAutorizacaoOfflineAsync(
            contexto.Caixa.Id, snapshotId, CancellationToken.None);

        var excecao = await contexto.Pdv.EmitirAutorizacaoGerencialOfflineAsync(
            contexto.Caixa.Id,
            new EmitirAutorizacaoGerencialOfflinePdvRequest(
                autorizacao.Id, snapshotId, autorizacao.ConcessaoProtegida,
                gerente.Login, "1234", null),
            CancellationToken.None);

        Assert.NotEqual(Guid.Empty, excecao.Id);
        Assert.Equal(autorizacao.Id, excecao.AutorizacaoOfflineId);
        Assert.Equal(gerente.Id, excecao.AutorizadorId);
        Assert.Equal(1, excecao.LimiteVendasAdicionais);
        Assert.Equal(500m, excecao.LimiteValorAdicional);
        Assert.True(excecao.EmitidaEmUtc < excecao.ExpiraEmUtc);
        Assert.True(excecao.ExpiraEmUtc <= autorizacao.ExpiraEmUtc);
        Assert.False(string.IsNullOrWhiteSpace(excecao.ConcessaoProtegida));
        var registro = await contexto.Db.Autorizacoes.SingleAsync();
        Assert.Equal(gerente.Id, registro.AutorizadorId);
        Assert.Equal(ResultadoAutorizacao.Aprovada, registro.Resultado);
    }

    [Fact]
    public async Task RejeitaExcecaoGerencialOfflineSemPermissaoDeFecharCaixa()
    {
        await using var contexto = await CriarContextoAsync(comCaixaAberto: true);
        var gerente = await CriarGerenteOfflineAsync(contexto, comPermissao: false);
        var snapshotId = Guid.NewGuid();
        var autorizacao = await contexto.Pdv.EmitirAutorizacaoOfflineAsync(
            contexto.Caixa.Id, snapshotId, CancellationToken.None);

        var erro = await Assert.ThrowsAsync<PdvException>(() =>
            contexto.Pdv.EmitirAutorizacaoGerencialOfflineAsync(
                contexto.Caixa.Id,
                new EmitirAutorizacaoGerencialOfflinePdvRequest(
                    autorizacao.Id, snapshotId, autorizacao.ConcessaoProtegida,
                    gerente.Login, "1234", null),
                CancellationToken.None));

        Assert.Equal(403, erro.StatusCode);
        Assert.Empty(await contexto.Db.Autorizacoes.ToListAsync());
    }

    [Fact]
    public async Task SincronizaUmaVendaAdicionalDeAteQuinhentosERejeitaExcessoEReplay()
    {
        await using var contexto = await CriarContextoAsync(comCaixaAberto: true);
        var gerente = await CriarGerenteOfflineAsync(contexto, comPermissao: true);
        var produto = await PrepararCarrinhoAsync(contexto, preco: 10m, estoque: 1000m);
        var operacao = await contexto.Db.OperacoesCaixa.SingleAsync();
        var snapshotId = Guid.NewGuid();
        var autorizacao = await contexto.Pdv.EmitirAutorizacaoOfflineAsync(
            contexto.Caixa.Id, snapshotId, CancellationToken.None);
        var excecao = await contexto.Pdv.EmitirAutorizacaoGerencialOfflineAsync(
            contexto.Caixa.Id,
            new EmitirAutorizacaoGerencialOfflinePdvRequest(
                autorizacao.Id, snapshotId, autorizacao.ConcessaoProtegida,
                gerente.Login, "1234", null),
            CancellationToken.None);
        var catalogo = await contexto.Pdv.ObterCatalogoOfflinePaginaAsync(
            contexto.Caixa.Id, snapshotId, 1, 50, CancellationToken.None);
        var produtoOffline = Assert.Single(catalogo.Produtos);

        for (var indice = 0; indice < 20; indice++)
        {
            var vendaNormal = CriarVendaOffline(
                contexto, operacao, produto, produtoOffline, snapshotId, autorizacao,
                quantidade: 1m, total: 10m);
            await contexto.Pdv.SincronizarVendaOfflineAsync(
                contexto.Caixa.Id, vendaNormal, CancellationToken.None);
        }

        var acimaDoLimite = CriarVendaOffline(
            contexto, operacao, produto, produtoOffline, snapshotId, autorizacao,
            quantidade: 51m, total: 510m) with
        {
            AutorizacaoGerencialOfflineId = excecao.Id,
            ConcessaoGerencialOfflineProtegida = excecao.ConcessaoProtegida
        };
        var erroValor = await Assert.ThrowsAsync<PdvException>(() =>
            contexto.Pdv.SincronizarVendaOfflineAsync(
                contexto.Caixa.Id, acimaDoLimite, CancellationToken.None));

        var vendaExtra = CriarVendaOffline(
            contexto, operacao, produto, produtoOffline, snapshotId, autorizacao,
            quantidade: 50m, total: 500m) with
        {
            AutorizacaoGerencialOfflineId = excecao.Id,
            ConcessaoGerencialOfflineProtegida = excecao.ConcessaoProtegida
        };
        await contexto.Pdv.SincronizarVendaOfflineAsync(
            contexto.Caixa.Id, vendaExtra, CancellationToken.None);

        var consumos = await contexto.Db.Auditoria
            .Where(x => x.Operacao == "VendaOffline.ConsumirConcessao")
            .ToListAsync();
        Assert.Equal(21, consumos.Count);
        var consumoExcecao = Assert.Single(
            consumos.Select(LerConsumoOffline),
            x => x.AutorizacaoGerencialOfflineId == excecao.Id);

        var replay = vendaExtra with { Id = Guid.NewGuid() };
        var erroReplay = await Assert.ThrowsAsync<PdvException>(() =>
            contexto.Pdv.SincronizarVendaOfflineAsync(
                contexto.Caixa.Id, replay, CancellationToken.None));

        Assert.Equal(409, erroValor.StatusCode);
        Assert.Equal(409, erroReplay.StatusCode);
        Assert.Equal(21, await contexto.Db.Vendas.CountAsync(x => x.Status == StatusVenda.Finalizada));
        Assert.False(await contexto.Db.Vendas.AnyAsync(x => x.Id == replay.Id));
        Assert.Equal(gerente.Id, consumoExcecao.AutorizadorId);
    }

    [Fact]
    public async Task SincronizaVendaOfflinePreservandoPrecoEAuditandoDivergenciaEEstoqueNegativo()
    {
        await using var contexto = await CriarContextoAsync(comCaixaAberto: true);
        var produto = await PrepararCarrinhoAsync(contexto, preco: 10m, estoque: 1m);
        var snapshotId = Guid.NewGuid();
        var autorizacao = await contexto.Pdv.EmitirAutorizacaoOfflineAsync(
            contexto.Caixa.Id, snapshotId, CancellationToken.None);
        var catalogo = await contexto.Pdv.ObterCatalogoOfflinePaginaAsync(
            contexto.Caixa.Id, snapshotId, 1, 50, CancellationToken.None);
        var produtoOffline = Assert.Single(catalogo.Produtos);
        var operacao = await contexto.Db.OperacoesCaixa.SingleAsync();
        var request = new VendaOfflineSincronizacaoPdvRequest(
            Guid.NewGuid(),
            $"filial:{contexto.Filial.Id}:caixa:{contexto.Caixa.Id}",
            snapshotId.ToString("D"),
            contexto.Empresa.Id,
            contexto.Filial.Id,
            contexto.Caixa.Id,
            operacao.Id,
            operacao.UsuarioAberturaId,
            DateTime.UtcNow,
            [
                new VendaOfflineItemPdvRequest(
                    produto.Id, produtoOffline.Descricao, produtoOffline.UnidadeMedida,
                    produtoOffline.Pesavel, produtoOffline.PrecisaoQuantidade,
                    produtoOffline.Cortesia, 2m, 10m, 20m,
                    produtoOffline.ConcessaoProdutoOffline)
            ],
            [new VendaOfflinePagamentoPdvRequest((int)FormaPagamento.Dinheiro, 20m, 20m)],
            20m,
            autorizacao.Id,
            autorizacao.ConcessaoProtegida);

        contexto.Db.CondicoesComerciaisProdutos.Single().PrecoVenda = 12m;
        contexto.Db.SaldosEstoque.Single().Quantidade = 1m;
        await contexto.Db.SaveChangesAsync();

        var sincronizada = await contexto.Pdv.SincronizarVendaOfflineAsync(
            contexto.Caixa.Id, request, CancellationToken.None);

        Assert.Equal(request.Id, sincronizada.VendaId);
        Assert.Equal(20m, sincronizada.Total);
        Assert.Equal(10m, Assert.Single(sincronizada.DivergenciasPreco).PrecoOffline);
        Assert.Equal(12m, sincronizada.DivergenciasPreco[0].PrecoAtual);
        Assert.Equal(-1m, Assert.Single(sincronizada.EstoquesNegativos).SaldoResultante);
        var venda = await contexto.Db.Vendas.SingleAsync(x => x.Id == request.Id);
        Assert.Equal(StatusVenda.Finalizada, venda.Status);
        Assert.Equal(request.CriadaEmUtc, venda.FinalizadaEmUtc);
        Assert.Equal(-1m, contexto.Db.SaldosEstoque.Single().Quantidade);
        Assert.Equal(10m, contexto.Db.ItensVenda.Single(x => x.VendaId == request.Id).PrecoUnitario);
        Assert.Contains(await contexto.Db.Auditoria.ToListAsync(),
            x => x.Operacao == "VendaOffline.Sincronizar" && x.EntidadeId == request.Id.ToString("D"));
    }

    [Fact]
    public async Task SincronizacaoOfflineIgualEIdempotenteERejeitaReplayDivergente()
    {
        await using var contexto = await CriarContextoAsync(comCaixaAberto: true);
        var produto = await PrepararCarrinhoAsync(contexto, preco: 10m, estoque: 5m);
        var snapshotId = Guid.NewGuid();
        var autorizacao = await contexto.Pdv.EmitirAutorizacaoOfflineAsync(
            contexto.Caixa.Id, snapshotId, CancellationToken.None);
        var catalogo = await contexto.Pdv.ObterCatalogoOfflinePaginaAsync(
            contexto.Caixa.Id, snapshotId, 1, 50, CancellationToken.None);
        var produtoOffline = Assert.Single(catalogo.Produtos);
        var operacao = await contexto.Db.OperacoesCaixa.SingleAsync();
        var request = new VendaOfflineSincronizacaoPdvRequest(
            Guid.NewGuid(), $"filial:{contexto.Filial.Id}:caixa:{contexto.Caixa.Id}",
            snapshotId.ToString("D"), contexto.Empresa.Id, contexto.Filial.Id,
            contexto.Caixa.Id, operacao.Id, operacao.UsuarioAberturaId, DateTime.UtcNow,
            [new VendaOfflineItemPdvRequest(
                produto.Id, produtoOffline.Descricao, produtoOffline.UnidadeMedida,
                produtoOffline.Pesavel, produtoOffline.PrecisaoQuantidade, produtoOffline.Cortesia,
                1m, 10m, 10m, produtoOffline.ConcessaoProdutoOffline)],
            [new VendaOfflinePagamentoPdvRequest((int)FormaPagamento.Dinheiro, 10m, 10m)],
            10m, autorizacao.Id, autorizacao.ConcessaoProtegida);

        var primeira = await contexto.Pdv.SincronizarVendaOfflineAsync(
            contexto.Caixa.Id, request, CancellationToken.None);
        var repetida = await contexto.Pdv.SincronizarVendaOfflineAsync(
            contexto.Caixa.Id, request, CancellationToken.None);
        var erro = await Assert.ThrowsAsync<PdvException>(() =>
            contexto.Pdv.SincronizarVendaOfflineAsync(contexto.Caixa.Id,
                request with
                {
                    Pagamentos = [new VendaOfflinePagamentoPdvRequest(
                        (int)FormaPagamento.Dinheiro, 9m, 9m)]
                }, CancellationToken.None));

        Assert.Equal(primeira.VendaId, repetida.VendaId);
        Assert.Equal(primeira.SincronizadaEmUtc, repetida.SincronizadaEmUtc);
        Assert.Equal(primeira.Total, repetida.Total);
        Assert.Equal(primeira.DivergenciasPreco, repetida.DivergenciasPreco);
        Assert.Equal(primeira.EstoquesNegativos, repetida.EstoquesNegativos);
        Assert.Equal(409, erro.StatusCode);
        Assert.Single(await contexto.Db.Vendas.Where(x => x.Id == request.Id).ToListAsync());
        Assert.Single(await contexto.Db.PagamentosVenda.Where(x => x.VendaId == request.Id).ToListAsync());
        Assert.Equal(4m, contexto.Db.SaldosEstoque.Single().Quantidade);
    }

    [Fact]
    public async Task ReconciliaVendaOfflineEmNovaOperacaoComGerenteEIdempotencia()
    {
        await using var contexto = await CriarContextoAsync(comCaixaAberto: true);
        var produto = await PrepararCarrinhoAsync(contexto, preco: 10m, estoque: 5m);
        var snapshotId = Guid.NewGuid();
        var autorizacao = await contexto.Pdv.EmitirAutorizacaoOfflineAsync(
            contexto.Caixa.Id, snapshotId, CancellationToken.None);
        var produtoOffline = Assert.Single((await contexto.Pdv.ObterCatalogoOfflinePaginaAsync(
            contexto.Caixa.Id, snapshotId, 1, 50, CancellationToken.None)).Produtos);
        var operacaoOrigem = await contexto.Db.OperacoesCaixa.SingleAsync();
        var vendaOffline = CriarVendaOffline(
            contexto, operacaoOrigem, produto, produtoOffline, snapshotId,
            autorizacao, quantidade: 1m, total: 10m);

        var caixaDestino = new Caixa
        {
            EmpresaId = contexto.Empresa.Id,
            FilialId = contexto.Filial.Id,
            Codigo = "02",
            Nome = "Balcão 2"
        };
        var operacaoDestino = new OperacaoCaixa
        {
            EmpresaId = contexto.Empresa.Id,
            FilialId = contexto.Filial.Id,
            CaixaId = caixaDestino.Id,
            UsuarioAberturaId = operacaoOrigem.UsuarioAberturaId
        };
        operacaoOrigem.EncerradoEmUtc = vendaOffline.CriadaEmUtc.AddMinutes(1);
        contexto.Db.Caixas.Add(caixaDestino);
        contexto.Db.OperacoesCaixa.Add(operacaoDestino);
        var gerente = await CriarGerenteOfflineAsync(contexto, comPermissao: true);
        await contexto.Db.SaveChangesAsync();

        var request = new ReconciliarVendaOfflinePdvRequest(
            vendaOffline, operacaoDestino.Id, gerente.Login, "1234", null,
            "Venda recebida offline antes do fechamento.");
        var primeira = await contexto.Pdv.ReconciliarVendaOfflineAsync(
            caixaDestino.Id, request, CancellationToken.None);
        var repetida = await contexto.Pdv.ReconciliarVendaOfflineAsync(
            caixaDestino.Id, request, CancellationToken.None);
        var outroCaixa = new Caixa
        {
            EmpresaId = contexto.Empresa.Id,
            FilialId = contexto.Filial.Id,
            Codigo = "03",
            Nome = "Balcão 3"
        };
        var outraOperacao = new OperacaoCaixa
        {
            EmpresaId = contexto.Empresa.Id,
            FilialId = contexto.Filial.Id,
            CaixaId = outroCaixa.Id,
            UsuarioAberturaId = operacaoOrigem.UsuarioAberturaId
        };
        contexto.Db.Caixas.Add(outroCaixa);
        contexto.Db.OperacoesCaixa.Add(outraOperacao);
        await contexto.Db.SaveChangesAsync();
        var erroOutroDestino = await Assert.ThrowsAsync<PdvException>(() =>
            contexto.Pdv.ReconciliarVendaOfflineAsync(
                outroCaixa.Id, request with { OperacaoDestinoId = outraOperacao.Id },
                CancellationToken.None));

        var venda = await contexto.Db.Vendas.SingleAsync(x => x.Id == vendaOffline.Id);
        Assert.Equal(operacaoDestino.Id, venda.OperacaoCaixaId);
        Assert.Equal(primeira.VendaId, repetida.VendaId);
        Assert.Equal(primeira.SincronizadaEmUtc, repetida.SincronizadaEmUtc);
        Assert.Equal(409, erroOutroDestino.StatusCode);
        Assert.Single(await contexto.Db.PagamentosVenda.Where(x => x.VendaId == vendaOffline.Id).ToListAsync());
        Assert.Equal(4m, contexto.Db.SaldosEstoque.Single().Quantidade);
        Assert.Single(await contexto.Db.Autorizacoes
            .Where(x => x.Operacao == "pdv.offline.reconciliar").ToListAsync());
        var auditoria = await contexto.Db.Auditoria.SingleAsync(x =>
            x.Id == vendaOffline.Id && x.Operacao == "VendaOffline.Sincronizar");
        Assert.Contains(operacaoOrigem.Id.ToString(), auditoria.ValoresPosteriores);
        Assert.Contains(operacaoDestino.Id.ToString(), auditoria.ValoresPosteriores);
        Assert.Contains(gerente.Id.ToString(), auditoria.ValoresPosteriores);
        Assert.Contains("Venda recebida offline antes do fechamento.", auditoria.ValoresPosteriores);
    }

    [Fact]
    public async Task RecusaReconciliacaoSemPermissaoGerencial()
    {
        await using var contexto = await CriarContextoAsync(comCaixaAberto: true);
        var produto = await PrepararCarrinhoAsync(contexto, preco: 10m, estoque: 5m);
        var snapshotId = Guid.NewGuid();
        var autorizacao = await contexto.Pdv.EmitirAutorizacaoOfflineAsync(
            contexto.Caixa.Id, snapshotId, CancellationToken.None);
        var produtoOffline = Assert.Single((await contexto.Pdv.ObterCatalogoOfflinePaginaAsync(
            contexto.Caixa.Id, snapshotId, 1, 50, CancellationToken.None)).Produtos);
        var operacaoOrigem = await contexto.Db.OperacoesCaixa.SingleAsync();
        var vendaOffline = CriarVendaOffline(
            contexto, operacaoOrigem, produto, produtoOffline, snapshotId,
            autorizacao, quantidade: 1m, total: 10m);
        var caixaDestino = new Caixa
        {
            EmpresaId = contexto.Empresa.Id,
            FilialId = contexto.Filial.Id,
            Codigo = "02",
            Nome = "Balcão 2"
        };
        var operacaoDestino = new OperacaoCaixa
        {
            EmpresaId = contexto.Empresa.Id,
            FilialId = contexto.Filial.Id,
            CaixaId = caixaDestino.Id,
            UsuarioAberturaId = operacaoOrigem.UsuarioAberturaId
        };
        contexto.Db.Caixas.Add(caixaDestino);
        contexto.Db.OperacoesCaixa.Add(operacaoDestino);
        var gerente = await CriarGerenteOfflineAsync(contexto, comPermissao: false);
        await contexto.Db.SaveChangesAsync();

        var request = new ReconciliarVendaOfflinePdvRequest(
            vendaOffline, operacaoDestino.Id, gerente.Login, "1234", null,
            "Venda recebida offline antes do fechamento.");
        var erroOperacaoAberta = await Assert.ThrowsAsync<PdvException>(() =>
            contexto.Pdv.ReconciliarVendaOfflineAsync(
                caixaDestino.Id, request, CancellationToken.None));
        operacaoOrigem.EncerradoEmUtc = vendaOffline.CriadaEmUtc.AddMinutes(1);
        await contexto.Db.SaveChangesAsync();
        var erroSemPermissao = await Assert.ThrowsAsync<PdvException>(() =>
            contexto.Pdv.ReconciliarVendaOfflineAsync(
                caixaDestino.Id, request, CancellationToken.None));

        Assert.Equal(409, erroOperacaoAberta.StatusCode);
        Assert.Equal(403, erroSemPermissao.StatusCode);
        Assert.Empty(await contexto.Db.Vendas.Where(x => x.Id == vendaOffline.Id).ToListAsync());
        Assert.Empty(await contexto.Db.Autorizacoes
            .Where(x => x.Operacao == "pdv.offline.reconciliar").ToListAsync());
        Assert.Equal(5m, contexto.Db.SaldosEstoque.Single().Quantidade);
    }

    [Fact]
    public async Task SincronizacaoOfflineRejeitaPrecoAdulteradoMesmoComTotalConsistente()
    {
        await using var contexto = await CriarContextoAsync(comCaixaAberto: true);
        var produto = await PrepararCarrinhoAsync(contexto, preco: 10m, estoque: 5m);
        var snapshotId = Guid.NewGuid();
        var autorizacao = await contexto.Pdv.EmitirAutorizacaoOfflineAsync(
            contexto.Caixa.Id, snapshotId, CancellationToken.None);
        var catalogo = await contexto.Pdv.ObterCatalogoOfflinePaginaAsync(
            contexto.Caixa.Id, snapshotId, 1, 50, CancellationToken.None);
        var produtoOffline = Assert.Single(catalogo.Produtos);
        var operacao = await contexto.Db.OperacoesCaixa.SingleAsync();
        var request = new VendaOfflineSincronizacaoPdvRequest(
            Guid.NewGuid(), $"filial:{contexto.Filial.Id}:caixa:{contexto.Caixa.Id}",
            snapshotId.ToString("D"), contexto.Empresa.Id, contexto.Filial.Id,
            contexto.Caixa.Id, operacao.Id, operacao.UsuarioAberturaId, DateTime.UtcNow,
            [new VendaOfflineItemPdvRequest(
                produto.Id, produtoOffline.Descricao, produtoOffline.UnidadeMedida,
                produtoOffline.Pesavel, produtoOffline.PrecisaoQuantidade, produtoOffline.Cortesia,
                1m, 10m, 10m, produtoOffline.ConcessaoProdutoOffline)],
            [new VendaOfflinePagamentoPdvRequest((int)FormaPagamento.Dinheiro, 10m, 10m)],
            10m, autorizacao.Id, autorizacao.ConcessaoProtegida);
        var adulterada = request with
        {
            Itens = [request.Itens[0] with { PrecoUnitario = 9m, Subtotal = 9m }],
            Pagamentos = [new VendaOfflinePagamentoPdvRequest(
                (int)FormaPagamento.Dinheiro, 9m, 9m)],
            Total = 9m
        };

        var erro = await Assert.ThrowsAsync<PdvException>(() =>
            contexto.Pdv.SincronizarVendaOfflineAsync(
                contexto.Caixa.Id, adulterada, CancellationToken.None));

        Assert.Equal(409, erro.StatusCode);
        Assert.Empty(await contexto.Db.Vendas.Where(x => x.Id == request.Id).ToListAsync());
        Assert.Equal(5m, contexto.Db.SaldosEstoque.Single().Quantidade);
    }

    [Fact]
    public async Task RenovarConcessaoNaoRedefineLimiteAcumuladoDaOperacao()
    {
        await using var contexto = await CriarContextoAsync(comCaixaAberto: true);
        var produto = await PrepararCarrinhoAsync(contexto, preco: 10m, estoque: 500m);
        var operacao = await contexto.Db.OperacoesCaixa.SingleAsync();

        var primeiroSnapshot = Guid.NewGuid();
        var primeiraAutorizacao = await contexto.Pdv.EmitirAutorizacaoOfflineAsync(
            contexto.Caixa.Id, primeiroSnapshot, CancellationToken.None);
        var primeiroCatalogo = await contexto.Pdv.ObterCatalogoOfflinePaginaAsync(
            contexto.Caixa.Id, primeiroSnapshot, 1, 50, CancellationToken.None);
        var primeiroProduto = Assert.Single(primeiroCatalogo.Produtos);
        var primeiraVenda = CriarVendaOffline(
            contexto, operacao, produto, primeiroProduto, primeiroSnapshot,
            primeiraAutorizacao, quantidade: 200m, total: 2000m);
        await contexto.Pdv.SincronizarVendaOfflineAsync(
            contexto.Caixa.Id, primeiraVenda, CancellationToken.None);

        var segundoSnapshot = Guid.NewGuid();
        var segundaAutorizacao = await contexto.Pdv.EmitirAutorizacaoOfflineAsync(
            contexto.Caixa.Id, segundoSnapshot, CancellationToken.None);
        var segundoCatalogo = await contexto.Pdv.ObterCatalogoOfflinePaginaAsync(
            contexto.Caixa.Id, segundoSnapshot, 1, 50, CancellationToken.None);
        var segundoProduto = Assert.Single(segundoCatalogo.Produtos);
        var segundaVenda = CriarVendaOffline(
            contexto, operacao, produto, segundoProduto, segundoSnapshot,
            segundaAutorizacao, quantidade: 1m, total: 10m);

        var erro = await Assert.ThrowsAsync<PdvException>(() =>
            contexto.Pdv.SincronizarVendaOfflineAsync(
                contexto.Caixa.Id, segundaVenda, CancellationToken.None));

        Assert.Equal(409, erro.StatusCode);
        Assert.Single(await contexto.Db.Vendas.Where(x => x.Id == primeiraVenda.Id).ToListAsync());
        Assert.Empty(await contexto.Db.Vendas.Where(x => x.Id == segundaVenda.Id).ToListAsync());
        Assert.Equal(300m, contexto.Db.SaldosEstoque.Single().Quantidade);
    }

    [Fact]
    public async Task FinalizaVendaComDinheiroBaixaEstoqueERegistraPagamento()
    {
        await using var contexto = await CriarContextoAsync(comCaixaAberto: true);
        var produto = await CriarProdutoAsync(contexto.Db, StatusProduto.Ativo, "7890012345678");
        contexto.Db.CondicoesComerciaisProdutos.Add(new CondicaoComercialProduto
        {
            EmpresaId = contexto.Empresa.Id,
            FilialId = contexto.Filial.Id,
            ProdutoId = produto.Id,
            PrecoVenda = 12.50m
        });
        contexto.Db.SaldosEstoque.Add(new SaldoEstoque
        {
            EmpresaId = contexto.Empresa.Id,
            FilialId = contexto.Filial.Id,
            ProdutoId = produto.Id,
            Quantidade = 5,
            Disponivel = true
        });
        await contexto.Db.SaveChangesAsync();

        await contexto.Pdv.AdicionarItemAsync(
            contexto.Caixa.Id,
            new AdicionarItemPdvRequest(produto.Id, 2),
            CancellationToken.None);

        var resultado = await contexto.Pdv.FinalizarVendaAsync(
            contexto.Caixa.Id,
            new FinalizarVendaPdvRequest(
                [new PagamentoPdvRequest(FormaPagamento.Dinheiro, 25m, 30m)],
                null),
            CancellationToken.None);

        Assert.Equal(25m, resultado.Total);
        Assert.Equal(5m, resultado.Troco);
        Assert.Equal(25m, await contexto.Db.PagamentosVenda
            .Where(x => x.VendaId == resultado.VendaId)
            .SumAsync(x => x.Valor));
        Assert.Equal(3m, await contexto.Db.SaldosEstoque
            .Where(x => x.ProdutoId == produto.Id && x.FilialId == contexto.Filial.Id)
            .Select(x => x.Quantidade)
            .SingleAsync());
        Assert.Contains(await contexto.Db.MovimentosEstoque
            .Where(x => x.FilialId == contexto.Filial.Id)
            .ToListAsync(),
            movimento => movimento.Tipo == TipoMovimentoEstoque.SaidaVenda &&
                         movimento.Quantidade == 2m);
        Assert.Equal(StatusVenda.Finalizada, await contexto.Db.Vendas
            .Where(x => x.Id == resultado.VendaId)
            .Select(x => x.Status)
            .SingleAsync());
    }

    [Fact]
    public async Task VendaUtilizaCreditoDoClienteSemPermitirSaldoNegativo()
    {
        await using var contexto = await CriarContextoAsync(comCaixaAberto: true);
        var produto = await PrepararCarrinhoAsync(contexto, preco: 10m, estoque: 2m);
        var cliente = new Cliente
        {
            EmpresaId = contexto.Empresa.Id,
            Nome = "Cliente crédito",
            SaldoCredito = 7m,
            Ativo = true
        };
        contexto.Db.Clientes.Add(cliente);
        contexto.Db.ConfiguracoesPagamentoFiliais.Add(new ConfiguracaoPagamentoFilial
        {
            EmpresaId = contexto.Empresa.Id,
            FilialId = contexto.Filial.Id,
            PermitePagamentoDividido = true
        });
        await contexto.Db.SaveChangesAsync();

        await contexto.Pdv.FinalizarVendaAsync(
            contexto.Caixa.Id,
            new FinalizarVendaPdvRequest(
                [
                    new PagamentoPdvRequest(FormaPagamento.CreditoCliente, 7m, null),
                    new PagamentoPdvRequest(FormaPagamento.Pix, 3m, 3m)
                ],
                cliente.Id),
            CancellationToken.None);

        Assert.Equal(0m, (await contexto.Db.Clientes.SingleAsync(x => x.Id == cliente.Id)).SaldoCredito);
        Assert.Equal(TipoMovimentoCreditoCliente.UtilizacaoVenda,
            (await contexto.Db.MovimentosCreditosClientes.SingleAsync()).Tipo);

        var erro = await Assert.ThrowsAsync<PdvException>(() =>
            contexto.Pdv.FinalizarVendaAsync(
                contexto.Caixa.Id,
                new FinalizarVendaPdvRequest(
                    [new PagamentoPdvRequest(FormaPagamento.CreditoCliente, 1m, null)],
                    cliente.Id),
                CancellationToken.None));
        Assert.Equal(409, erro.StatusCode);
    }

    [Fact]
    public async Task CancelamentoDeVendaRestaurarCreditoUtilizado()
    {
        await using var contexto = await CriarContextoAsync(comCaixaAberto: true);
        await PrepararCarrinhoAsync(contexto, preco: 10m, estoque: 2m);
        var cliente = new Cliente
        {
            EmpresaId = contexto.Empresa.Id,
            Nome = "Cliente do cancelamento",
            SaldoCredito = 7m,
            Ativo = true
        };
        contexto.Db.Clientes.Add(cliente);
        contexto.Db.ConfiguracoesPagamentoFiliais.Add(new ConfiguracaoPagamentoFilial
        {
            EmpresaId = contexto.Empresa.Id,
            FilialId = contexto.Filial.Id,
            PermitePagamentoDividido = true
        });
        await contexto.Db.SaveChangesAsync();

        var finalizacao = await contexto.Pdv.FinalizarVendaAsync(
            contexto.Caixa.Id,
            new FinalizarVendaPdvRequest(
                [
                    new PagamentoPdvRequest(FormaPagamento.CreditoCliente, 7m, null),
                    new PagamentoPdvRequest(FormaPagamento.Pix, 3m, null)
                ],
                cliente.Id),
            CancellationToken.None);

        await contexto.Pdv.CancelarVendaAsync(
            contexto.Caixa.Id,
            finalizacao.VendaId,
            new CancelarVendaPdvRequest(
                "Cancelamento solicitado pelo cliente",
                ConfirmouEstornoFinanceiro: true),
            CancellationToken.None);

        var atualizado = await contexto.Db.Clientes.SingleAsync(x => x.Id == cliente.Id);
        Assert.Equal(7m, atualizado.SaldoCredito);
        var movimentos = await contexto.Db.MovimentosCreditosClientes
            .OrderBy(x => x.Tipo)
            .ToListAsync();
        Assert.Equal(2, movimentos.Count);
        var movimento = Assert.Single(movimentos,
            x => x.Tipo == TipoMovimentoCreditoCliente.RestauracaoCancelamento);
        Assert.Equal(7m, movimento.Valor);
        Assert.Equal(0m, movimento.SaldoAnterior);
        Assert.Equal(7m, movimento.SaldoResultante);
    }

    [Fact]
    public async Task UsoParcialDoValeEmiteSaldoComValidadeOriginalECancelamentoRestauraValeOrigem()
    {
        await using var contexto = await CriarContextoAsync(comCaixaAberto: true);
        await PrepararCarrinhoAsync(contexto, preco: 10m, estoque: 2m);
        var vendaId = (await contexto.Pdv.ObterCarrinhoAsync(contexto.Caixa.Id, CancellationToken.None)).VendaId!.Value;
        var validadeOriginal = DateTime.UtcNow.AddDays(90);
        var vale = new ValeTroca
        {
            EmpresaId = contexto.Empresa.Id,
            FilialEmissaoId = contexto.Filial.Id,
            DevolucaoVendaId = Guid.NewGuid(),
            Codigo = "1234567890123456",
            Saldo = 6m,
            EmitidoEmUtc = DateTime.UtcNow.AddDays(-90),
            ValidoAteUtc = validadeOriginal
        };
        contexto.Db.ValesTroca.Add(vale);
        contexto.Db.ConfiguracoesPagamentoFiliais.Add(new ConfiguracaoPagamentoFilial
        {
            EmpresaId = contexto.Empresa.Id,
            FilialId = contexto.Filial.Id,
            PermitePagamentoDividido = true
        });
        await contexto.Db.SaveChangesAsync();

        var solicitacao = new FinalizarVendaPdvRequest(
            [
                new PagamentoPdvRequest(FormaPagamento.ValeTroca, 4m, null, vale.Codigo),
                new PagamentoPdvRequest(FormaPagamento.Dinheiro, 6m, null)
            ],
            VendaId: vendaId);
        var finalizacao = await contexto.Pdv.FinalizarVendaAsync(
            contexto.Caixa.Id, solicitacao, CancellationToken.None);

        var novoVale = Assert.Single(await contexto.Db.ValesTroca
            .Where(x => x.ValeOrigemId == vale.Id).ToListAsync());
        Assert.NotEqual(vale.Codigo, novoVale.Codigo);
        Assert.Equal(2m, novoVale.Saldo);
        Assert.Equal(validadeOriginal, novoVale.ValidoAteUtc);
        Assert.Equal(0m, vale.Saldo);
        Assert.Contains(finalizacao.ValesTrocaEmitidos, x => x.Codigo == novoVale.Codigo);
        var finalizacaoRepetida = await contexto.Pdv.FinalizarVendaAsync(
            contexto.Caixa.Id, solicitacao, CancellationToken.None);
        Assert.Equal(finalizacao.VendaId, finalizacaoRepetida.VendaId);
        Assert.Equal(novoVale.Codigo, Assert.Single(finalizacaoRepetida.ValesTrocaEmitidos).Codigo);
        Assert.Single(await contexto.Db.MovimentosValesTroca
            .Where(x => x.Tipo == TipoMovimentoValeTroca.Utilizacao).ToListAsync());
        var tentativaDivergente = solicitacao with
        {
            Pagamentos =
            [
                new PagamentoPdvRequest(FormaPagamento.ValeTroca, 3m, null, vale.Codigo),
                new PagamentoPdvRequest(FormaPagamento.Dinheiro, 7m, null)
            ]
        };
        var conflito = await Assert.ThrowsAsync<PdvException>(() =>
            contexto.Pdv.FinalizarVendaAsync(
                contexto.Caixa.Id, tentativaDivergente, CancellationToken.None));
        Assert.Equal(409, conflito.StatusCode);
        Assert.Single(await contexto.Db.MovimentosValesTroca
            .Where(x => x.Tipo == TipoMovimentoValeTroca.Utilizacao).ToListAsync());

        await contexto.Pdv.CancelarVendaAsync(
            contexto.Caixa.Id, finalizacao.VendaId,
            new CancelarVendaPdvRequest("Cancelamento com restauração do vale", true),
            CancellationToken.None);

        Assert.Equal(4m, vale.Saldo);
        Assert.Equal(SituacaoValeTroca.Disponivel, vale.Situacao);
        Assert.Equal(2m, novoVale.Saldo);
        Assert.Contains(await contexto.Db.MovimentosValesTroca.ToListAsync(),
            x => x.Tipo == TipoMovimentoValeTroca.RestauracaoCancelamento &&
                 x.ValeTrocaId == vale.Id && x.Valor == 4m);
    }

    [Fact]
    public async Task FinalizacaoRejeitaValeVencidoSemConsumirSaldo()
    {
        await using var contexto = await CriarContextoAsync(comCaixaAberto: true);
        await PrepararCarrinhoAsync(contexto, preco: 10m, estoque: 2m);
        var vale = new ValeTroca
        {
            EmpresaId = contexto.Empresa.Id,
            FilialEmissaoId = contexto.Filial.Id,
            DevolucaoVendaId = Guid.NewGuid(),
            Codigo = "9876543210987654",
            Saldo = 10m,
            EmitidoEmUtc = DateTime.UtcNow.AddDays(-200),
            ValidoAteUtc = DateTime.UtcNow.AddSeconds(-1)
        };
        contexto.Db.ValesTroca.Add(vale);
        await contexto.Db.SaveChangesAsync();

        var erro = await Assert.ThrowsAsync<PdvException>(() =>
            contexto.Pdv.FinalizarVendaAsync(
                contexto.Caixa.Id,
                new FinalizarVendaPdvRequest(
                    [new PagamentoPdvRequest(FormaPagamento.ValeTroca, 10m, null, vale.Codigo)]),
                CancellationToken.None));

        Assert.Equal(409, erro.StatusCode);
        Assert.Equal(10m, vale.Saldo);
        Assert.Empty(await contexto.Db.MovimentosValesTroca.ToListAsync());
    }

    [Fact]
    public async Task PoliticaPodeBloquearUsoParcialDoValeTroca()
    {
        await using var contexto = await CriarContextoAsync(comCaixaAberto: true);
        await PrepararCarrinhoAsync(contexto, preco: 10m, estoque: 2m);
        var vale = new ValeTroca
        {
            EmpresaId = contexto.Empresa.Id,
            FilialEmissaoId = contexto.Filial.Id,
            DevolucaoVendaId = Guid.NewGuid(),
            Codigo = "1111222233334444",
            Saldo = 15m,
            EmitidoEmUtc = DateTime.UtcNow.AddDays(-1),
            ValidoAteUtc = DateTime.UtcNow.AddDays(179)
        };
        contexto.Db.ValesTroca.Add(vale);
        contexto.Db.PoliticasDevolucao.Add(new PoliticaDevolucao
        {
            EmpresaId = contexto.Empresa.Id,
            PrazoDias = 30,
            ValidadeValeTrocaDias = 180,
            PermiteUsoParcialValeTroca = false,
            LimiteValesTrocaPorVenda = 1
        });
        contexto.Db.ConfiguracoesPagamentoFiliais.Add(new ConfiguracaoPagamentoFilial
        {
            EmpresaId = contexto.Empresa.Id,
            FilialId = contexto.Filial.Id,
            PermitePagamentoDividido = true
        });
        await contexto.Db.SaveChangesAsync();

        var erro = await Assert.ThrowsAsync<PdvException>(() =>
            contexto.Pdv.FinalizarVendaAsync(
                contexto.Caixa.Id,
                new FinalizarVendaPdvRequest(
                    [
                        new PagamentoPdvRequest(FormaPagamento.ValeTroca, 5m, null, vale.Codigo),
                        new PagamentoPdvRequest(FormaPagamento.Dinheiro, 5m, null)
                    ]),
                CancellationToken.None));

        Assert.Equal(409, erro.StatusCode);
        Assert.Equal(15m, vale.Saldo);
        Assert.Empty(await contexto.Db.MovimentosValesTroca.ToListAsync());
    }

    [Fact]
    public async Task FinalizacaoComPagamentoDiferenteDoTotalFalhaSemAlterarVenda()
    {
        await using var contexto = await CriarContextoAsync(comCaixaAberto: true);
        var produto = await CriarProdutoAsync(contexto.Db, StatusProduto.Ativo, "7890012345678");
        contexto.Db.CondicoesComerciaisProdutos.Add(new CondicaoComercialProduto
        {
            EmpresaId = contexto.Empresa.Id,
            FilialId = contexto.Filial.Id,
            ProdutoId = produto.Id,
            PrecoVenda = 12.50m
        });
        contexto.Db.SaldosEstoque.Add(new SaldoEstoque
        {
            EmpresaId = contexto.Empresa.Id,
            FilialId = contexto.Filial.Id,
            ProdutoId = produto.Id,
            Quantidade = 5,
            Disponivel = true
        });
        await contexto.Db.SaveChangesAsync();
        await contexto.Pdv.AdicionarItemAsync(
            contexto.Caixa.Id,
            new AdicionarItemPdvRequest(produto.Id, 2),
            CancellationToken.None);

        var erro = await Assert.ThrowsAsync<PdvException>(() =>
            contexto.Pdv.FinalizarVendaAsync(
                contexto.Caixa.Id,
                new FinalizarVendaPdvRequest(
                    [new PagamentoPdvRequest(FormaPagamento.Dinheiro, 10m, 10m)],
                    null),
                CancellationToken.None));

        Assert.Equal(400, erro.StatusCode);
        Assert.False(await contexto.Db.PagamentosVenda.AnyAsync());
        Assert.Equal(StatusVenda.EmAndamento, await contexto.Db.Vendas
            .Select(x => x.Status)
            .SingleAsync());
        Assert.Equal(5m, await contexto.Db.SaldosEstoque
            .Select(x => x.Quantidade)
            .SingleAsync());
    }

    [Fact]
    public async Task FinalizacaoRevalidaEstoqueAntesDeConcluirVenda()
    {
        await using var contexto = await CriarContextoAsync(comCaixaAberto: true);
        var produto = await CriarProdutoAsync(contexto.Db, StatusProduto.Ativo, "7890012345678");
        contexto.Db.CondicoesComerciaisProdutos.Add(new CondicaoComercialProduto
        {
            EmpresaId = contexto.Empresa.Id,
            FilialId = contexto.Filial.Id,
            ProdutoId = produto.Id,
            PrecoVenda = 12.50m
        });
        var saldo = new SaldoEstoque
        {
            EmpresaId = contexto.Empresa.Id,
            FilialId = contexto.Filial.Id,
            ProdutoId = produto.Id,
            Quantidade = 5,
            Disponivel = true
        };
        contexto.Db.SaldosEstoque.Add(saldo);
        await contexto.Db.SaveChangesAsync();
        await contexto.Pdv.AdicionarItemAsync(
            contexto.Caixa.Id,
            new AdicionarItemPdvRequest(produto.Id, 3),
            CancellationToken.None);

        saldo.Quantidade = 1;
        await contexto.Db.SaveChangesAsync();

        var erro = await Assert.ThrowsAsync<PdvException>(() =>
            contexto.Pdv.FinalizarVendaAsync(
                contexto.Caixa.Id,
                new FinalizarVendaPdvRequest(
                    [new PagamentoPdvRequest(FormaPagamento.Pix, 37.50m, null)],
                    null),
                CancellationToken.None));

        Assert.Equal(409, erro.StatusCode);
        Assert.Equal(StatusVenda.EmAndamento, await contexto.Db.Vendas
            .Select(x => x.Status)
            .SingleAsync());
        Assert.False(await contexto.Db.PagamentosVenda.AnyAsync());
    }

    [Fact]
    public async Task FinalizacaoDeVendaVaziaFalhaSemCriarPagamento()
    {
        await using var contexto = await CriarContextoAsync(comCaixaAberto: true);

        var erro = await Assert.ThrowsAsync<PdvException>(() =>
            contexto.Pdv.FinalizarVendaAsync(
                contexto.Caixa.Id,
                new FinalizarVendaPdvRequest(
                    [new PagamentoPdvRequest(FormaPagamento.Dinheiro, 10m, 10m)],
                    null),
                CancellationToken.None));

        Assert.Equal(409, erro.StatusCode);
        Assert.False(await contexto.Db.Vendas.AnyAsync());
        Assert.False(await contexto.Db.PagamentosVenda.AnyAsync());
    }

    [Fact]
    public async Task AlteracaoDePrecoAposAdicionarItemBloqueiaFinalizacao()
    {
        await using var contexto = await CriarContextoAsync(comCaixaAberto: true);
        var produto = await CriarProdutoAsync(contexto.Db, StatusProduto.Ativo, "7890012345678");
        var condicao = new CondicaoComercialProduto
        {
            EmpresaId = contexto.Empresa.Id,
            FilialId = contexto.Filial.Id,
            ProdutoId = produto.Id,
            PrecoVenda = 10m
        };
        contexto.Db.CondicoesComerciaisProdutos.Add(condicao);
        contexto.Db.SaldosEstoque.Add(new SaldoEstoque
        {
            EmpresaId = contexto.Empresa.Id,
            FilialId = contexto.Filial.Id,
            ProdutoId = produto.Id,
            Quantidade = 5,
            Disponivel = true
        });
        await contexto.Db.SaveChangesAsync();
        await contexto.Pdv.AdicionarItemAsync(
            contexto.Caixa.Id,
            new AdicionarItemPdvRequest(produto.Id, 1),
            CancellationToken.None);

        condicao.PrecoVenda = 12m;
        await contexto.Db.SaveChangesAsync();

        var erro = await Assert.ThrowsAsync<PdvException>(() =>
            contexto.Pdv.FinalizarVendaAsync(
                contexto.Caixa.Id,
                new FinalizarVendaPdvRequest(
                    [new PagamentoPdvRequest(FormaPagamento.Dinheiro, 10m, 10m)],
                    null),
                CancellationToken.None));

        Assert.Equal(409, erro.StatusCode);
        Assert.Equal(StatusVenda.EmAndamento, await contexto.Db.Vendas
            .Select(x => x.Status).SingleAsync());
        Assert.False(await contexto.Db.PagamentosVenda.AnyAsync());
        Assert.Equal(5m, await contexto.Db.SaldosEstoque
            .Select(x => x.Quantidade).SingleAsync());
    }

    [Fact]
    public async Task SegundaFinalizacaoDaMesmaVendaFalhaSemDuplicarPagamentoOuEstoque()
    {
        await using var contexto = await CriarContextoAsync(comCaixaAberto: true);
        var produto = await PrepararCarrinhoAsync(contexto, preco: 10m, estoque: 2m);

        var finalizacao = await contexto.Pdv.FinalizarVendaAsync(
            contexto.Caixa.Id,
            new FinalizarVendaPdvRequest(
                [new PagamentoPdvRequest(FormaPagamento.Dinheiro, 10m, 10m)],
                null),
            CancellationToken.None);

        var erro = await Assert.ThrowsAsync<PdvException>(() =>
            contexto.Pdv.FinalizarVendaAsync(
                contexto.Caixa.Id,
                new FinalizarVendaPdvRequest(
                    [new PagamentoPdvRequest(FormaPagamento.Dinheiro, 10m, 10m)],
                    null),
                CancellationToken.None));

        Assert.Equal(409, erro.StatusCode);
        Assert.Equal(1, await contexto.Db.PagamentosVenda.CountAsync());
        Assert.Equal(1m, await contexto.Db.SaldosEstoque
            .Where(x => x.ProdutoId == produto.Id)
            .Select(x => x.Quantidade).SingleAsync());
        Assert.Equal(StatusVenda.Finalizada, await contexto.Db.Vendas
            .Where(x => x.Id == finalizacao.VendaId)
            .Select(x => x.Status).SingleAsync());
    }

    [Fact]
    public async Task ConfiguracaoDaFilialBloqueiaPagamentoDivididoQuandoDesabilitado()
    {
        await using var contexto = await CriarContextoAsync(comCaixaAberto: true);
        await PrepararCarrinhoAsync(contexto, preco: 10m, estoque: 1m);
        contexto.Db.ConfiguracoesPagamentoFiliais.Add(new ConfiguracaoPagamentoFilial
        {
            EmpresaId = contexto.Empresa.Id,
            FilialId = contexto.Filial.Id,
            PermitePagamentoDividido = false
        });
        await contexto.Db.SaveChangesAsync();

        var erro = await Assert.ThrowsAsync<PdvException>(() =>
            contexto.Pdv.FinalizarVendaAsync(
                contexto.Caixa.Id,
                new FinalizarVendaPdvRequest(
                [
                    new PagamentoPdvRequest(FormaPagamento.Dinheiro, 5m, 5m),
                    new PagamentoPdvRequest(FormaPagamento.Pix, 5m, null)
                ]),
                CancellationToken.None));

        Assert.Equal(409, erro.StatusCode);
        Assert.False(await contexto.Db.PagamentosVenda.AnyAsync());
        Assert.Equal(1m, await contexto.Db.SaldosEstoque
            .Select(x => x.Quantidade)
            .SingleAsync());
        Assert.Equal(StatusVenda.EmAndamento, await contexto.Db.Vendas
            .Select(x => x.Status)
            .SingleAsync());
    }

    [Fact]
    public async Task ConfiguracaoDaFilialExigeValorRecebidoEPermiteFinalizarQuandoInformado()
    {
        await using var contexto = await CriarContextoAsync(comCaixaAberto: true);
        var produto = await PrepararCarrinhoAsync(contexto, preco: 10m, estoque: 1m);
        contexto.Db.ConfiguracoesPagamentoFiliais.Add(new ConfiguracaoPagamentoFilial
        {
            EmpresaId = contexto.Empresa.Id,
            FilialId = contexto.Filial.Id,
            PermitePagamentoDividido = false,
            ExigeRecebidoPix = true
        });
        await contexto.Db.SaveChangesAsync();

        var erro = await Assert.ThrowsAsync<PdvException>(() =>
            contexto.Pdv.FinalizarVendaAsync(
                contexto.Caixa.Id,
                new FinalizarVendaPdvRequest(
                    [new PagamentoPdvRequest(FormaPagamento.Pix, 10m, null)]),
                CancellationToken.None));

        Assert.Equal(400, erro.StatusCode);
        Assert.False(await contexto.Db.PagamentosVenda.AnyAsync());
        Assert.Equal(1m, await contexto.Db.SaldosEstoque
            .Where(x => x.ProdutoId == produto.Id)
            .Select(x => x.Quantidade)
            .SingleAsync());

        await contexto.Pdv.FinalizarVendaAsync(
            contexto.Caixa.Id,
            new FinalizarVendaPdvRequest(
                [new PagamentoPdvRequest(FormaPagamento.Pix, 10m, 10m)]),
            CancellationToken.None);

        var pagamento = await contexto.Db.PagamentosVenda.SingleAsync();
        Assert.Equal(FormaPagamento.Pix, pagamento.Forma);
        Assert.Equal(10m, pagamento.ValorRecebido);
        Assert.Equal(0m, await contexto.Db.SaldosEstoque
            .Where(x => x.ProdutoId == produto.Id)
            .Select(x => x.Quantidade)
            .SingleAsync());
    }

    private static VendaOfflineSincronizacaoPdvRequest CriarVendaOffline(
        ContextoTeste contexto,
        OperacaoCaixa operacao,
        Produto produto,
        ProdutoConsultaPdvDto produtoOffline,
        Guid snapshotId,
        AutorizacaoOfflinePdvDto autorizacao,
        decimal quantidade,
        decimal total)
        => new(
            Guid.NewGuid(),
            $"filial:{contexto.Filial.Id}:caixa:{contexto.Caixa.Id}",
            snapshotId.ToString("D"),
            contexto.Empresa.Id,
            contexto.Filial.Id,
            contexto.Caixa.Id,
            operacao.Id,
            operacao.UsuarioAberturaId,
            DateTime.UtcNow,
            [
                new VendaOfflineItemPdvRequest(
                    produto.Id, produtoOffline.Descricao, produtoOffline.UnidadeMedida,
                    produtoOffline.Pesavel, produtoOffline.PrecisaoQuantidade,
                    produtoOffline.Cortesia, quantidade, produtoOffline.PrecoVenda!.Value,
                    total, produtoOffline.ConcessaoProdutoOffline)
            ],
            [new VendaOfflinePagamentoPdvRequest((int)FormaPagamento.Dinheiro, total, total)],
            total,
            autorizacao.Id,
            autorizacao.ConcessaoProtegida);

    private static async Task<ContextoTeste> CriarContextoAsync(bool comCaixaAberto)
    {
        var empresa = new Empresa { Codigo = "EMPRESA", RazaoSocial = "Empresa de teste", Cnpj = "12345678000199" };
        var filial = new Filial { EmpresaId = empresa.Id, Codigo = "01", Nome = "Matriz" };
        var perfil = new Perfil { EmpresaId = empresa.Id, Nome = "Operador", Tipo = TipoPerfil.Operador };
        var usuario = new Usuario { EmpresaId = empresa.Id, Nome = "Operador", Login = "operador", PerfilId = perfil.Id };
        var caixa = new Caixa { EmpresaId = empresa.Id, FilialId = filial.Id, Codigo = "01", Nome = "Balcão 1" };
        var permissaoCaixa = new Permissao { Codigo = "caixa.consultar", Descricao = "Consultar caixas" };
        var permissaoCancelamento = new Permissao { Codigo = "venda.cancelar", Descricao = "Cancelar vendas" };
        var permissaoFecharCaixa = new Permissao { Codigo = "caixa.fechar", Descricao = "Fechar caixas" };
        var usuarioAtual = new UsuarioAtualFalso(empresa.Id, usuario.Id);
        var opcoes = new DbContextOptionsBuilder<PdvDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString(), new InMemoryDatabaseRoot())
            .AddInterceptors(new AuditoriaInterceptor(usuarioAtual))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        var db = new PdvDbContext(opcoes, usuarioAtual);
        db.Empresas.Add(empresa);
        db.Filiais.Add(filial);
        db.Perfis.Add(perfil);
        db.Usuarios.Add(usuario);
        db.Caixas.Add(caixa);
        db.Permissoes.Add(permissaoCaixa);
        db.Permissoes.Add(permissaoCancelamento);
        db.Permissoes.Add(permissaoFecharCaixa);
        db.PerfisPermissoes.Add(new PerfilPermissao
        {
            EmpresaId = empresa.Id, PerfilId = perfil.Id, PermissaoId = permissaoCaixa.Id
        });
        db.PerfisPermissoes.Add(new PerfilPermissao
        {
            EmpresaId = empresa.Id, PerfilId = perfil.Id, PermissaoId = permissaoCancelamento.Id
        });
        db.UsuariosFiliais.Add(new UsuarioFilial
        {
            EmpresaId = empresa.Id, UsuarioId = usuario.Id, FilialId = filial.Id
        });
        if (comCaixaAberto)
            db.OperacoesCaixa.Add(new OperacaoCaixa
            {
                EmpresaId = empresa.Id,
                FilialId = filial.Id,
                CaixaId = caixa.Id,
                UsuarioAberturaId = usuario.Id
            });
        await db.SaveChangesAsync();

        var autenticacao = new AutenticacaoService(
            db, new PasswordHasher<Usuario>(), new EmpresaContextoLogin(),
            TimeProvider.System, NullLogger<AutenticacaoService>.Instance);
        var protectionProvider = new EphemeralDataProtectionProvider();
        var service = new PdvService(
            db, usuarioAtual, new AutorizacaoPermissaoService(db), autenticacao,
            new ValeTrocaService(db),
            new AutorizacaoOfflinePdvService(protectionProvider, TimeProvider.System),
            new ProvaProdutoOfflinePdvService(protectionProvider, TimeProvider.System));
        return new ContextoTeste(db, empresa, filial, caixa, service);
    }

    private static async Task<Usuario> CriarGerenteOfflineAsync(
        ContextoTeste contexto, bool comPermissao)
    {
        var perfil = new Perfil
        {
            EmpresaId = contexto.Empresa.Id,
            Nome = "Gerente de teste",
            Tipo = TipoPerfil.Gerente
        };
        var gerente = new Usuario
        {
            EmpresaId = contexto.Empresa.Id,
            Nome = "Gerente",
            Login = "gerente",
            PerfilId = perfil.Id,
            Status = StatusUsuario.Ativo
        };
        gerente.PinHash = new PasswordHasher<Usuario>().HashPassword(gerente, "1234");
        contexto.Db.Perfis.Add(perfil);
        contexto.Db.Usuarios.Add(gerente);
        contexto.Db.UsuariosFiliais.Add(new UsuarioFilial
        {
            EmpresaId = contexto.Empresa.Id,
            UsuarioId = gerente.Id,
            FilialId = contexto.Filial.Id
        });
        if (comPermissao)
        {
            var permissao = await contexto.Db.Permissoes
                .SingleAsync(x => x.Codigo == "caixa.fechar");
            contexto.Db.PerfisPermissoes.Add(new PerfilPermissao
            {
                EmpresaId = contexto.Empresa.Id,
                PerfilId = perfil.Id,
                PermissaoId = permissao.Id
            });
        }
        await contexto.Db.SaveChangesAsync();
        return gerente;
    }

    private static ConsumoOfflineTeste LerConsumoOffline(RegistroAuditoria registro)
        => System.Text.Json.JsonSerializer.Deserialize<ConsumoOfflineTeste>(
            registro.ValoresPosteriores!)!;

    private static async Task<Produto> PrepararCarrinhoAsync(
        ContextoTeste contexto, decimal preco, decimal estoque)
    {
        var produto = await CriarProdutoAsync(contexto.Db, StatusProduto.Ativo, "7890012345678");
        contexto.Db.CondicoesComerciaisProdutos.Add(new CondicaoComercialProduto
        {
            EmpresaId = contexto.Empresa.Id,
            FilialId = contexto.Filial.Id,
            ProdutoId = produto.Id,
            PrecoVenda = preco
        });
        contexto.Db.SaldosEstoque.Add(new SaldoEstoque
        {
            EmpresaId = contexto.Empresa.Id,
            FilialId = contexto.Filial.Id,
            ProdutoId = produto.Id,
            Quantidade = estoque,
            Disponivel = true
        });
        await contexto.Db.SaveChangesAsync();
        await contexto.Pdv.AdicionarItemAsync(
            contexto.Caixa.Id,
            new AdicionarItemPdvRequest(produto.Id, 1m),
            CancellationToken.None);
        return produto;
    }

    private static async Task<Produto> CriarProdutoAsync(
        PdvDbContext db, StatusProduto status, string codigoBarras)
    {
        var departamento = new Departamento { Nome = "Alimentos" };
        var categoria = new Categoria { Nome = "Mercearia", Departamento = departamento };
        var subcategoria = new Subcategoria { Nome = "Grãos", Categoria = categoria };
        var produto = new Produto
        {
            Descricao = "Arroz integral",
            UnidadeMedida = "UN",
            Status = status,
            Subcategoria = subcategoria,
            CodigosBarras = [new CodigoBarrasProduto { Codigo = codigoBarras }]
        };
        db.Produtos.Add(produto);
        await db.SaveChangesAsync();
        return produto;
    }

    private sealed record ContextoTeste(
        PdvDbContext Db, Empresa Empresa, Filial Filial, Caixa Caixa, PdvService Pdv) : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => Db.DisposeAsync();
    }

    private sealed record ConsumoOfflineTeste(
        Guid? AutorizacaoGerencialOfflineId, Guid? AutorizadorId);

    private sealed class UsuarioAtualFalso(Guid empresaId, Guid usuarioId) : IUsuarioAtual
    {
        public Guid? UsuarioId => usuarioId;
        public Guid? EmpresaId => empresaId;
        public Guid? FilialId => null;
    }
}
