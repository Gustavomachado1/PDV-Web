using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using PDV.API.Servicos;
using PDV.Application;
using PDV.Domain;
using PDV.Infrastructure;
using Xunit;

namespace PDV.API.Tests;

public class DevolucaoServiceTests
{
    [Fact]
    public async Task DevolucaoEmCaixaDiferenteSoPodeSerConsultadaQuandoPoliticaPermiteAposFechamento()
    {
        await using var contexto = await CriarContextoAsync(permiteAposFechamento: false);

        var erro = await Assert.ThrowsAsync<DevolucaoException>(() =>
            contexto.Servico.ObterVendaAsync(contexto.Venda.Id, CancellationToken.None));

        Assert.Equal(409, erro.StatusCode);
    }

    [Fact]
    public async Task DevolucaoForaDoPrazoBloqueiaQuandoPoliticaNaoPermiteExcecao()
    {
        await using var contexto = await CriarContextoAsync(
            permiteAposFechamento: true, diasDesdeVenda: 45);

        var erro = await Assert.ThrowsAsync<DevolucaoException>(() =>
            contexto.Servico.ObterVendaAsync(contexto.Venda.Id, CancellationToken.None));

        Assert.Equal(409, erro.StatusCode);
    }

    [Fact]
    public async Task DevolucaoForaDoPrazoExigePermissaoEspecifica()
    {
        await using var contexto = await CriarContextoAsync(
            permiteAposFechamento: true,
            permiteForaDoPrazo: true,
            diasDesdeVenda: 45);

        var erro = await Assert.ThrowsAsync<DevolucaoException>(() =>
            contexto.Servico.RegistrarAsync(
                contexto.Venda.Id,
                CriarSolicitacao(contexto, justificativaForaDoPrazo: "Exceção solicitada"),
                CancellationToken.None));

        Assert.Equal(403, erro.StatusCode);
        Assert.Empty(await contexto.Db.DevolucoesVendas.ToListAsync());
    }

    [Fact]
    public async Task DevolucaoForaDoPrazoExigeJustificativaMesmoComPermissao()
    {
        await using var contexto = await CriarContextoAsync(
            permiteAposFechamento: true,
            permiteForaDoPrazo: true,
            usuarioPodeAutorizarForaDoPrazo: true,
            diasDesdeVenda: 45);

        var erro = await Assert.ThrowsAsync<DevolucaoException>(() =>
            contexto.Servico.RegistrarAsync(
                contexto.Venda.Id,
                CriarSolicitacao(contexto, justificativaForaDoPrazo: " "),
                CancellationToken.None));

        Assert.Equal(403, erro.StatusCode);
        Assert.Empty(await contexto.Db.DevolucoesVendas.ToListAsync());
    }

    [Fact]
    public async Task DevolucaoForaDoPrazoAutorizadaRegistraJustificativaNoHistorico()
    {
        await using var contexto = await CriarContextoAsync(
            permiteAposFechamento: true,
            permiteForaDoPrazo: true,
            usuarioPodeAutorizarForaDoPrazo: true,
            diasDesdeVenda: 45);

        var resultado = await contexto.Servico.RegistrarAsync(
            contexto.Venda.Id,
            CriarSolicitacao(contexto, justificativaForaDoPrazo: "  Exceção aprovada  "),
            CancellationToken.None);
        var historico = await contexto.Servico.ListarHistoricoAsync(
            contexto.Venda.Id, CancellationToken.None);

        var registro = Assert.Single(historico.Devolucoes);
        Assert.Equal(resultado.DevolucaoId, registro.DevolucaoId);
        Assert.True(registro.ForaDoPrazo);
        Assert.Equal("Exceção aprovada", registro.JustificativaForaDoPrazo);
    }

    [Fact]
    public async Task HistoricoContinuaDisponivelQuandoPoliticaBloqueiaNovasDevolucoes()
    {
        await using var contexto = await CriarContextoAsync(permiteAposFechamento: false);

        var historico = await contexto.Servico.ListarHistoricoAsync(
            contexto.Venda.Id, CancellationToken.None);

        Assert.Equal(contexto.Venda.Id, historico.VendaId);
        Assert.Empty(historico.Devolucoes);
    }

    [Fact]
    public async Task RegistrarDevolucaoAposFechamentoAtualizaEstoqueEPreservaHistorico()
    {
        await using var contexto = await CriarContextoAsync(permiteAposFechamento: true);

        var devolucao = await contexto.Servico.RegistrarAsync(
            contexto.Venda.Id,
            new RegistrarDevolucaoRequest(
                contexto.Motivo.Id,
                contexto.OperacaoAberta.Id,
                [new ItemDevolucaoSolicitado(contexto.ItemVenda.Id, 1m, DestinoItemDevolvido.ReintegrarEstoque)],
                ConfirmouEstornoFinanceiro: true),
            CancellationToken.None);

        var historico = await contexto.Servico.ListarHistoricoAsync(
            contexto.Venda.Id, CancellationToken.None);
        var registro = Assert.Single(historico.Devolucoes);
        Assert.Equal(devolucao.DevolucaoId, registro.DevolucaoId);
        Assert.Equal(contexto.OperacaoAberta.Id, registro.OperacaoCaixaId);
        Assert.Equal("02", registro.CaixaCodigo);
        Assert.Equal("Caixa atual", registro.CaixaNome);
        Assert.Equal(contexto.Usuario.Id, registro.UsuarioId);
        Assert.Equal("Operador", registro.UsuarioNome);
        Assert.Equal("Produto com defeito", registro.Motivo);
        Assert.Equal(10m, registro.Total);
        Assert.Equal(10m, Assert.Single(registro.Pagamentos).Valor);
        var itemDevolvido = Assert.Single(registro.Itens);
        Assert.Equal("Arroz integral", itemDevolvido.Descricao);
        Assert.Equal(1m, itemDevolvido.Quantidade);
        Assert.Equal(DestinoItemDevolvido.ReintegrarEstoque, itemDevolvido.Destino);
        Assert.Equal(1m, await contexto.Db.SaldosEstoque
            .Where(x => x.ProdutoId == contexto.ItemVenda.ProdutoId)
            .Select(x => x.Quantidade)
            .SingleAsync());
    }

    [Fact]
    public async Task DevolucaoPodeGerarCreditoNoClienteIdentificado()
    {
        await using var contexto = await CriarContextoAsync(permiteAposFechamento: true);
        var cliente = new Cliente
        {
            EmpresaId = contexto.Venda.EmpresaId,
            Nome = "Cliente crédito",
            Ativo = true
        };
        contexto.Db.Clientes.Add(cliente);
        contexto.Venda.ClienteId = cliente.Id;
        await contexto.Db.SaveChangesAsync();

        await contexto.Servico.RegistrarAsync(
            contexto.Venda.Id,
            new RegistrarDevolucaoRequest(
                contexto.Motivo.Id,
                contexto.OperacaoAberta.Id,
                [new ItemDevolucaoSolicitado(contexto.ItemVenda.Id, 1m, DestinoItemDevolvido.ReintegrarEstoque)],
                ConfirmouEstornoFinanceiro: true,
                GerarCreditoCliente: true),
            CancellationToken.None);

        var atualizado = await contexto.Db.Clientes.SingleAsync(x => x.Id == cliente.Id);
        Assert.Equal(10m, atualizado.SaldoCredito);
        var movimento = await contexto.Db.MovimentosCreditosClientes.SingleAsync();
        Assert.Equal(TipoMovimentoCreditoCliente.GeracaoDevolucao, movimento.Tipo);
        Assert.Equal(10m, movimento.Valor);
        Assert.Equal(10m, movimento.SaldoResultante);
    }

    [Fact]
    public async Task DevolucaoPodeEmitirValeTrocaNumericoComValidadePadrao()
    {
        await using var contexto = await CriarContextoAsync(permiteAposFechamento: true);

        var resultado = await contexto.Servico.RegistrarAsync(
            contexto.Venda.Id,
            new RegistrarDevolucaoRequest(
                contexto.Motivo.Id,
                contexto.OperacaoAberta.Id,
                [new ItemDevolucaoSolicitado(contexto.ItemVenda.Id, 1m, DestinoItemDevolvido.ReintegrarEstoque)],
                ConfirmouEstornoFinanceiro: true,
                GerarValeTroca: true),
            CancellationToken.None);

        var vale = await contexto.Db.ValesTroca.SingleAsync();
        Assert.Equal(resultado.CodigoValeTroca, vale.Codigo);
        Assert.Matches("^[0-9]{16}$", vale.Codigo);
        Assert.Equal(10m, vale.Saldo);
        Assert.Equal(180, (vale.ValidoAteUtc - vale.EmitidoEmUtc).Days);
        Assert.Equal(TipoMovimentoValeTroca.Emissao,
            (await contexto.Db.MovimentosValesTroca.SingleAsync()).Tipo);
        Assert.Equal(FormaPagamento.ValeTroca,
            (await contexto.Db.PagamentosDevolucoesVendas.SingleAsync()).Forma);
    }

    [Fact]
    public async Task DevolucaoParcialDeVendaPagaComValeRestauraSaldoAoValeOriginal()
    {
        await using var contexto = await CriarContextoAsync(permiteAposFechamento: true);
        var pagamentoOriginal = await contexto.Db.PagamentosVenda.SingleAsync();
        var vale = new ValeTroca
        {
            EmpresaId = contexto.Venda.EmpresaId,
            FilialEmissaoId = contexto.Venda.FilialId,
            DevolucaoVendaId = Guid.NewGuid(),
            Codigo = "2222333344445555",
            Saldo = 0m,
            EmitidoEmUtc = DateTime.UtcNow.AddDays(-1),
            ValidoAteUtc = DateTime.UtcNow.AddDays(179),
            Situacao = SituacaoValeTroca.Utilizado
        };
        contexto.Db.ValesTroca.Add(vale);
        pagamentoOriginal.Forma = FormaPagamento.ValeTroca;
        pagamentoOriginal.ValeTrocaId = vale.Id;
        await contexto.Db.SaveChangesAsync();

        await contexto.Servico.RegistrarAsync(
            contexto.Venda.Id, CriarSolicitacao(contexto), CancellationToken.None);

        Assert.Equal(10m, vale.Saldo);
        Assert.Equal(SituacaoValeTroca.Disponivel, vale.Situacao);
        var movimento = Assert.Single(await contexto.Db.MovimentosValesTroca.ToListAsync());
        Assert.Equal(TipoMovimentoValeTroca.RestauracaoDevolucao, movimento.Tipo);
        Assert.Equal(10m, movimento.Valor);
        Assert.Equal(vale.Id, (await contexto.Db.PagamentosDevolucoesVendas.SingleAsync()).ValeTrocaId);
    }

    [Fact]
    public async Task DevolucaoComCreditoExigeClienteIdentificado()
    {
        await using var contexto = await CriarContextoAsync(permiteAposFechamento: true);

        var erro = await Assert.ThrowsAsync<DevolucaoException>(() =>
            contexto.Servico.RegistrarAsync(
                contexto.Venda.Id,
                new RegistrarDevolucaoRequest(
                    contexto.Motivo.Id,
                    contexto.OperacaoAberta.Id,
                    [new ItemDevolucaoSolicitado(contexto.ItemVenda.Id, 1m, DestinoItemDevolvido.ReintegrarEstoque)],
                    ConfirmouEstornoFinanceiro: true,
                    GerarCreditoCliente: true),
                CancellationToken.None));

        Assert.Equal(400, erro.StatusCode);
    }

    [Fact]
    public async Task DevolucoesParciaisAcumuladasNaoPodemExcederQuantidadeVendida()
    {
        await using var contexto = await CriarContextoAsync(permiteAposFechamento: true);
        var primeiraDevolucao = CriarSolicitacao(contexto);

        await contexto.Servico.RegistrarAsync(
            contexto.Venda.Id, primeiraDevolucao, CancellationToken.None);

        var tentativaExcedente = primeiraDevolucao with
        {
            Itens =
            [
                new ItemDevolucaoSolicitado(
                    contexto.ItemVenda.Id, 2m, DestinoItemDevolvido.ReintegrarEstoque)
            ]
        };
        var erro = await Assert.ThrowsAsync<DevolucaoException>(() =>
            contexto.Servico.RegistrarAsync(
                contexto.Venda.Id, tentativaExcedente, CancellationToken.None));

        Assert.Equal(409, erro.StatusCode);
        Assert.Single(await contexto.Db.DevolucoesVendas.ToListAsync());
        Assert.Single(await contexto.Db.PagamentosDevolucoesVendas.ToListAsync());
        Assert.Equal(1m, await contexto.Db.SaldosEstoque
            .Select(x => x.Quantidade)
            .SingleAsync());
    }

    [Fact]
    public async Task DevolucoesParciaisRespeitamAsFormasDePagamentoOriginaisRestantes()
    {
        await using var contexto = await CriarContextoAsync(permiteAposFechamento: true);
        var pagamentoDinheiro = await contexto.Db.PagamentosVenda.SingleAsync();
        pagamentoDinheiro.Valor = 10m;
        contexto.Db.PagamentosVenda.Add(new PagamentoVenda
        {
            EmpresaId = contexto.Venda.EmpresaId,
            FilialId = contexto.Venda.FilialId,
            VendaId = contexto.Venda.Id,
            Forma = FormaPagamento.Pix,
            Valor = 10m
        });
        await contexto.Db.SaveChangesAsync();

        await contexto.Servico.RegistrarAsync(
            contexto.Venda.Id, CriarSolicitacao(contexto), CancellationToken.None);
        await contexto.Servico.RegistrarAsync(
            contexto.Venda.Id, CriarSolicitacao(contexto), CancellationToken.None);

        var pagamentosDevolvidos = await contexto.Db.PagamentosDevolucoesVendas.ToListAsync();
        Assert.Equal(2, pagamentosDevolvidos.Count);
        Assert.Contains(pagamentosDevolvidos, x =>
            x.Forma == FormaPagamento.Dinheiro && x.Valor == 10m);
        Assert.Contains(pagamentosDevolvidos, x =>
            x.Forma == FormaPagamento.Pix && x.Valor == 10m);
        Assert.Equal(2, await contexto.Db.DevolucoesVendas.CountAsync());
    }

    [Fact]
    public async Task RegistrarDevolucaoAposFechamentoBloqueiaQuandoPoliticaNaoPermite()
    {
        await using var contexto = await CriarContextoAsync(permiteAposFechamento: false);

        var erro = await Assert.ThrowsAsync<DevolucaoException>(() =>
            contexto.Servico.RegistrarAsync(
                contexto.Venda.Id,
                new RegistrarDevolucaoRequest(
                    contexto.Motivo.Id,
                    contexto.OperacaoAberta.Id,
                    [new ItemDevolucaoSolicitado(contexto.ItemVenda.Id, 1m, DestinoItemDevolvido.Descartar)],
                    ConfirmouEstornoFinanceiro: true),
                CancellationToken.None));

        Assert.Equal(409, erro.StatusCode);
        Assert.Empty(await contexto.Db.DevolucoesVendas.ToListAsync());
        Assert.Equal(0m, await contexto.Db.SaldosEstoque
            .Select(x => x.Quantidade)
            .SingleAsync());
    }

    [Fact]
    public async Task DevolucaoEmCaixaDiferenteFalhaQuandoNaoHaDinheiroDisponivel()
    {
        await using var contexto = await CriarContextoAsync(permiteAposFechamento: true);
        contexto.OperacaoAberta.ValorInicial = 0m;
        await contexto.Db.SaveChangesAsync();

        var erro = await Assert.ThrowsAsync<DevolucaoException>(() =>
            contexto.Servico.RegistrarAsync(
                contexto.Venda.Id,
                new RegistrarDevolucaoRequest(
                    contexto.Motivo.Id,
                    contexto.OperacaoAberta.Id,
                    [new ItemDevolucaoSolicitado(contexto.ItemVenda.Id, 1m, DestinoItemDevolvido.ReintegrarEstoque)],
                    ConfirmouEstornoFinanceiro: true),
                CancellationToken.None));

        Assert.Equal(409, erro.StatusCode);
        Assert.Empty(await contexto.Db.DevolucoesVendas.ToListAsync());
        Assert.Empty(await contexto.Db.PagamentosDevolucoesVendas.ToListAsync());
        Assert.Equal(0m, await contexto.Db.SaldosEstoque
            .Select(x => x.Quantidade)
            .SingleAsync());
    }

    private static RegistrarDevolucaoRequest CriarSolicitacao(
        ContextoTeste contexto, string? justificativaForaDoPrazo = null)
        => new(
            contexto.Motivo.Id,
            contexto.OperacaoAberta.Id,
            [new ItemDevolucaoSolicitado(
                contexto.ItemVenda.Id, 1m, DestinoItemDevolvido.ReintegrarEstoque)],
            ConfirmouEstornoFinanceiro: true,
            JustificativaForaDoPrazo: justificativaForaDoPrazo);

    private static async Task<ContextoTeste> CriarContextoAsync(
        bool permiteAposFechamento,
        bool permiteForaDoPrazo = false,
        bool usuarioPodeAutorizarForaDoPrazo = false,
        int diasDesdeVenda = 1)
    {
        var empresa = new Empresa
        {
            Codigo = "EMPRESA",
            RazaoSocial = "Empresa de teste",
            Cnpj = "12345678000199"
        };
        var filial = new Filial { EmpresaId = empresa.Id, Codigo = "01", Nome = "Matriz" };
        var perfil = new Perfil { EmpresaId = empresa.Id, Nome = "Operador", Tipo = TipoPerfil.Operador };
        var usuario = new Usuario
        {
            EmpresaId = empresa.Id,
            Nome = "Operador",
            Login = "operador",
            PerfilId = perfil.Id
        };
        var permissoes = new List<Permissao>
        {
            new() { Codigo = "venda.devolver", Descricao = "Registrar devoluções" }
        };
        if (usuarioPodeAutorizarForaDoPrazo)
            permissoes.Add(new Permissao
            {
                Codigo = "venda.devolver.fora.prazo",
                Descricao = "Autorizar devoluções fora do prazo"
            });
        var caixaFechado = new Caixa
        {
            EmpresaId = empresa.Id,
            FilialId = filial.Id,
            Codigo = "01",
            Nome = "Caixa original"
        };
        var caixaAberto = new Caixa
        {
            EmpresaId = empresa.Id,
            FilialId = filial.Id,
            Codigo = "02",
            Nome = "Caixa atual"
        };
        var usuarioAtual = new UsuarioAtualFalso(empresa.Id, usuario.Id);
        var options = new DbContextOptionsBuilder<PdvDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString(), new InMemoryDatabaseRoot())
            .AddInterceptors(new AuditoriaInterceptor(usuarioAtual))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        var db = new PdvDbContext(options, usuarioAtual);
        var operacaoOriginal = new OperacaoCaixa
        {
            EmpresaId = empresa.Id,
            FilialId = filial.Id,
            CaixaId = caixaFechado.Id,
            UsuarioAberturaId = usuario.Id,
            EncerradoEmUtc = DateTime.UtcNow.AddHours(-1)
        };
        var operacaoAberta = new OperacaoCaixa
        {
            EmpresaId = empresa.Id,
            FilialId = filial.Id,
            CaixaId = caixaAberto.Id,
            UsuarioAberturaId = usuario.Id,
            ValorInicial = 100m
        };
        var venda = new Venda
        {
            EmpresaId = empresa.Id,
            FilialId = filial.Id,
            OperacaoCaixaId = operacaoOriginal.Id,
            OperadorId = usuario.Id,
            Status = StatusVenda.Finalizada,
            FinalizadaEmUtc = DateTime.UtcNow.AddDays(-diasDesdeVenda)
        };
        var itemVenda = new ItemVenda
        {
            EmpresaId = empresa.Id,
            FilialId = filial.Id,
            VendaId = venda.Id,
            ProdutoId = Guid.NewGuid(),
            DescricaoProduto = "Arroz integral",
            UnidadeMedida = "UN",
            Quantidade = 2m,
            PrecoUnitario = 10m,
            Subtotal = 20m
        };
        var motivo = new MotivoDevolucao
        {
            EmpresaId = empresa.Id,
            Nome = "Produto com defeito",
            Padrao = true
        };
        db.Empresas.Add(empresa);
        db.Filiais.Add(filial);
        db.Perfis.Add(perfil);
        db.Usuarios.Add(usuario);
        db.Permissoes.AddRange(permissoes);
        db.PerfisPermissoes.AddRange(permissoes.Select(permissao => new PerfilPermissao
        {
            EmpresaId = empresa.Id,
            PerfilId = perfil.Id,
            PermissaoId = permissao.Id
        }));
        db.UsuariosFiliais.Add(new UsuarioFilial
        {
            EmpresaId = empresa.Id,
            UsuarioId = usuario.Id,
            FilialId = filial.Id
        });
        db.Caixas.AddRange(caixaFechado, caixaAberto);
        db.OperacoesCaixa.AddRange(operacaoOriginal, operacaoAberta);
        db.Vendas.Add(venda);
        db.ItensVenda.Add(itemVenda);
        db.PagamentosVenda.Add(new PagamentoVenda
        {
            EmpresaId = empresa.Id,
            FilialId = filial.Id,
            VendaId = venda.Id,
            Forma = FormaPagamento.Dinheiro,
            Valor = 20m
        });
        db.MotivosDevolucao.Add(motivo);
        db.PoliticasDevolucao.Add(new PoliticaDevolucao
        {
            EmpresaId = empresa.Id,
            PrazoDias = 30,
            PermiteAposFechamento = permiteAposFechamento,
            PermiteForaDoPrazo = permiteForaDoPrazo
        });
        db.SaldosEstoque.Add(new SaldoEstoque
        {
            EmpresaId = empresa.Id,
            FilialId = filial.Id,
            ProdutoId = itemVenda.ProdutoId,
            Quantidade = 0m,
            Disponivel = true
        });
        await db.SaveChangesAsync();

        var service = new DevolucaoService(
            db, usuarioAtual, new AutorizacaoPermissaoService(db), new ValeTrocaService(db));
        return new ContextoTeste(db, usuario, venda, itemVenda, motivo, operacaoAberta, service);
    }

    [Fact]
    public async Task ValeTrocaServicePermiteListarPorClienteEConsultaComLimiteDeTentativas()
    {
        await using var contexto = await CriarContextoAsync(permiteAposFechamento: true);
        var clienteId = Guid.NewGuid();
        var valeService = new ValeTrocaService(contexto.Db);

        var vale = new ValeTroca
        {
            EmpresaId = contexto.Venda.EmpresaId,
            FilialEmissaoId = contexto.Venda.FilialId,
            DevolucaoVendaId = Guid.NewGuid(),
            ClienteId = clienteId,
            Codigo = "9999888877776666",
            Saldo = 50m,
            EmitidoEmUtc = DateTime.UtcNow,
            ValidoAteUtc = DateTime.UtcNow.AddDays(30),
            Situacao = SituacaoValeTroca.Disponivel
        };
        contexto.Db.ValesTroca.Add(vale);
        await contexto.Db.SaveChangesAsync();

        var valesCliente = await valeService.ListarPorClienteAsync(clienteId, CancellationToken.None);
        var valesDto = Assert.Single(valesCliente);
        Assert.Equal("9999888877776666", valesDto.Codigo);

        for (var i = 0; i < 5; i++)
        {
            await Assert.ThrowsAsync<PdvException>(() =>
                valeService.ConsultarAsync("0000000000000000", null, CancellationToken.None));
        }

        var ex = await Assert.ThrowsAsync<PdvException>(() =>
            valeService.ConsultarAsync("0000000000000000", null, CancellationToken.None));
        Assert.Equal(409, ex.StatusCode);
    }

    private sealed record ContextoTeste(
        PdvDbContext Db,
        Usuario Usuario,
        Venda Venda,
        ItemVenda ItemVenda,
        MotivoDevolucao Motivo,
        OperacaoCaixa OperacaoAberta,
        DevolucaoService Servico) : IAsyncDisposable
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
