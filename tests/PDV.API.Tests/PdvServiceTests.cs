using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.AspNetCore.Identity;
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

        var paginaUm = await contexto.Pdv.ObterCatalogoOfflinePaginaAsync(
            contexto.Caixa.Id, 1, 1, CancellationToken.None);
        var paginaDois = await contexto.Pdv.ObterCatalogoOfflinePaginaAsync(
            contexto.Caixa.Id, 2, 1, CancellationToken.None);

        var produtoPaginaUm = Assert.Single(paginaUm.Produtos);
        Assert.Equal(primeiro.Id, produtoPaginaUm.ProdutoId);
        Assert.Equal(8.75m, produtoPaginaUm.PrecoVenda);
        Assert.True(produtoPaginaUm.EstoqueConfigurado);
        Assert.Equal(12, produtoPaginaUm.QuantidadeEstoque);
        Assert.True(paginaUm.TemMais);
        Assert.Equal(2, paginaDois.Pagina);
        Assert.False(paginaDois.TemMais);
        Assert.Equal(segundo.Id, Assert.Single(paginaDois.Produtos).ProdutoId);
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

    private static async Task<ContextoTeste> CriarContextoAsync(bool comCaixaAberto)
    {
        var empresa = new Empresa { Codigo = "EMPRESA", RazaoSocial = "Empresa de teste", Cnpj = "12345678000199" };
        var filial = new Filial { EmpresaId = empresa.Id, Codigo = "01", Nome = "Matriz" };
        var perfil = new Perfil { EmpresaId = empresa.Id, Nome = "Operador", Tipo = TipoPerfil.Operador };
        var usuario = new Usuario { EmpresaId = empresa.Id, Nome = "Operador", Login = "operador", PerfilId = perfil.Id };
        var caixa = new Caixa { EmpresaId = empresa.Id, FilialId = filial.Id, Codigo = "01", Nome = "Balcão 1" };
        var permissaoCaixa = new Permissao { Codigo = "caixa.consultar", Descricao = "Consultar caixas" };
        var permissaoCancelamento = new Permissao { Codigo = "venda.cancelar", Descricao = "Cancelar vendas" };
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
        var service = new PdvService(
            db, usuarioAtual, new AutorizacaoPermissaoService(db), autenticacao, new ValeTrocaService(db));
        return new ContextoTeste(db, empresa, filial, caixa, service);
    }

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

    private sealed class UsuarioAtualFalso(Guid empresaId, Guid usuarioId) : IUsuarioAtual
    {
        public Guid? UsuarioId => usuarioId;
        public Guid? EmpresaId => empresaId;
        public Guid? FilialId => null;
    }
}
