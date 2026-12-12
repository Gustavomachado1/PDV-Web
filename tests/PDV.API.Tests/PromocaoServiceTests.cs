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

public class PromocaoServiceTests
{
    [Fact]
    public async Task CriarEListarPromocaoComSucesso()
    {
        await using var contexto = await CriarContextoAsync();
        var produto = await CriarProdutoAsync(contexto.Db);

        var request = new SalvarPromocaoRequest(
            FilialId: null,
            Nome: "Promocao de Inauguracao",
            TipoDesconto: TipoDescontoPromocao.Percentual,
            ValorDesconto: 10m,
            DataInicioUtc: DateTime.UtcNow.AddDays(-1),
            DataFimUtc: DateTime.UtcNow.AddDays(10),
            Ativa: true,
            ProdutoIds: [produto.Id],
            CategoriaIds: null);

        var dto = await contexto.PromocaoService.CriarAsync(request, CancellationToken.None);

        Assert.NotEqual(Guid.Empty, dto.Id);
        Assert.Equal("Promocao de Inauguracao", dto.Nome);
        Assert.Equal(TipoDescontoPromocao.Percentual, dto.TipoDesconto);
        Assert.Equal(10m, dto.ValorDesconto);
        Assert.Single(dto.ProdutoIds);
        Assert.Equal(produto.Id, dto.ProdutoIds[0]);

        var lista = await contexto.PromocaoService.ListarAsync(contexto.Filial.Id, CancellationToken.None);
        Assert.Single(lista);
        Assert.Equal(dto.Id, lista[0].Id);
    }

    [Fact]
    public async Task PromocaoAplicaDescontoAutomaticoNoCarrinhoPdv()
    {
        await using var contexto = await CriarContextoAsync();
        var produto = await CriarProdutoAsync(contexto.Db);

        contexto.Db.CondicoesComerciaisProdutos.Add(new CondicaoComercialProduto
        {
            EmpresaId = contexto.EmpresaId,
            FilialId = contexto.Filial.Id,
            ProdutoId = produto.Id,
            PrecoVenda = 100.00m
        });
        contexto.Db.SaldosEstoque.Add(new SaldoEstoque
        {
            EmpresaId = contexto.EmpresaId,
            FilialId = contexto.Filial.Id,
            ProdutoId = produto.Id,
            Quantidade = 50m,
            Disponivel = true
        });
        var caixa = new Caixa { EmpresaId = contexto.EmpresaId, FilialId = contexto.Filial.Id, Codigo = "C1", Nome = "Caixa 1", Ativo = true };
        contexto.Db.Caixas.Add(caixa);
        var operacao = new OperacaoCaixa
        {
            EmpresaId = contexto.EmpresaId,
            FilialId = contexto.Filial.Id,
            CaixaId = caixa.Id,
            UsuarioAberturaId = contexto.UsuarioId,
            AbertoEmUtc = DateTime.UtcNow.AddHours(-1)
        };
        contexto.Db.OperacoesCaixa.Add(operacao);
        await contexto.Db.SaveChangesAsync();

        await contexto.PromocaoService.CriarAsync(new SalvarPromocaoRequest(
            FilialId: contexto.Filial.Id,
            Nome: "Desconto 15%",
            TipoDesconto: TipoDescontoPromocao.Percentual,
            ValorDesconto: 15m,
            DataInicioUtc: DateTime.UtcNow.AddDays(-1),
            DataFimUtc: DateTime.UtcNow.AddDays(5),
            Ativa: true,
            ProdutoIds: [produto.Id],
            CategoriaIds: null), CancellationToken.None);

        var carrinho = await contexto.PdvService.AdicionarItemAsync(
            caixa.Id, new AdicionarItemPdvRequest(produto.Id, 2m), CancellationToken.None);

        Assert.NotNull(carrinho.VendaId);
        Assert.Single(carrinho.Itens);
        Assert.Equal(85.00m, carrinho.Itens[0].PrecoUnitario);
        Assert.Equal(170.00m, carrinho.Total);
    }

    [Fact]
    public async Task PromocaoValorFixoAplicaDescontoNoCarrinhoPdv()
    {
        await using var contexto = await CriarContextoAsync();
        var produto = await CriarProdutoAsync(contexto.Db);

        contexto.Db.CondicoesComerciaisProdutos.Add(new CondicaoComercialProduto
        {
            EmpresaId = contexto.EmpresaId,
            FilialId = contexto.Filial.Id,
            ProdutoId = produto.Id,
            PrecoVenda = 50.00m
        });
        contexto.Db.SaldosEstoque.Add(new SaldoEstoque
        {
            EmpresaId = contexto.EmpresaId,
            FilialId = contexto.Filial.Id,
            ProdutoId = produto.Id,
            Quantidade = 50m,
            Disponivel = true
        });
        var caixa = new Caixa { EmpresaId = contexto.EmpresaId, FilialId = contexto.Filial.Id, Codigo = "C1", Nome = "Caixa 1", Ativo = true };
        contexto.Db.Caixas.Add(caixa);
        var operacao = new OperacaoCaixa
        {
            EmpresaId = contexto.EmpresaId,
            FilialId = contexto.Filial.Id,
            CaixaId = caixa.Id,
            UsuarioAberturaId = contexto.UsuarioId,
            AbertoEmUtc = DateTime.UtcNow.AddHours(-1)
        };
        contexto.Db.OperacoesCaixa.Add(operacao);
        await contexto.Db.SaveChangesAsync();

        await contexto.PromocaoService.CriarAsync(new SalvarPromocaoRequest(
            FilialId: null,
            Nome: "Desconto 10 Reais",
            TipoDesconto: TipoDescontoPromocao.ValorFixo,
            ValorDesconto: 10.00m,
            DataInicioUtc: DateTime.UtcNow.AddDays(-1),
            DataFimUtc: DateTime.UtcNow.AddDays(5),
            Ativa: true,
            ProdutoIds: [produto.Id],
            CategoriaIds: null), CancellationToken.None);

        var carrinho = await contexto.PdvService.AdicionarItemAsync(
            caixa.Id, new AdicionarItemPdvRequest(produto.Id, 1m), CancellationToken.None);

        Assert.Equal(40.00m, carrinho.Itens[0].PrecoUnitario);
        Assert.Equal(40.00m, carrinho.Total);
    }

    private static async Task<ContextoTeste> CriarContextoAsync()
    {
        var empresa = new Empresa { Codigo = "EMPRESA", RazaoSocial = "Empresa de teste", Cnpj = "12345678000199" };
        var filial = new Filial { EmpresaId = empresa.Id, Codigo = "01", Nome = "Matriz" };
        var perfil = new Perfil { EmpresaId = empresa.Id, Nome = "Administrador", Tipo = TipoPerfil.Administrador };
        var usuario = new Usuario { EmpresaId = empresa.Id, Nome = "Admin", Login = "admin", PerfilId = perfil.Id };
        var permissaoGerenciar = new Permissao { Codigo = "promocao.gerenciar", Descricao = "Gerenciar promoções" };
        var permissaoCaixa = new Permissao { Codigo = "caixa.consultar", Descricao = "Consultar caixa" };
        var usuarioAtual = new UsuarioAtualFalso(empresa.Id, usuario.Id);
        var options = new DbContextOptionsBuilder<PdvDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString(), new InMemoryDatabaseRoot())
            .AddInterceptors(new AuditoriaInterceptor(usuarioAtual))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        var db = new PdvDbContext(options, usuarioAtual);
        db.Empresas.Add(empresa);
        db.Filiais.Add(filial);
        db.Perfis.Add(perfil);
        db.Usuarios.Add(usuario);
        db.Permissoes.AddRange(permissaoGerenciar, permissaoCaixa);
        db.PerfisPermissoes.AddRange(
            new PerfilPermissao { EmpresaId = empresa.Id, PerfilId = perfil.Id, PermissaoId = permissaoGerenciar.Id },
            new PerfilPermissao { EmpresaId = empresa.Id, PerfilId = perfil.Id, PermissaoId = permissaoCaixa.Id }
        );
        db.UsuariosFiliais.Add(new UsuarioFilial
        {
            EmpresaId = empresa.Id, UsuarioId = usuario.Id, FilialId = filial.Id
        });
        await db.SaveChangesAsync();
        var autorizacao = new AutorizacaoPermissaoService(db);
        var promocaoService = new PromocaoService(db, usuarioAtual, autorizacao);
        var autenticacao = new AutenticacaoService(
            db, new PasswordHasher<Usuario>(), new EmpresaContextoLogin(),
            TimeProvider.System, NullLogger<AutenticacaoService>.Instance);
        var protectionProvider = new EphemeralDataProtectionProvider();
        var pdvService = new PdvService(
            db, usuarioAtual, autorizacao, autenticacao,
            new ValeTrocaService(db),
            new AutorizacaoOfflinePdvService(protectionProvider, TimeProvider.System),
            new ProvaProdutoOfflinePdvService(protectionProvider, TimeProvider.System));
        return new ContextoTeste(db, empresa.Id, usuario.Id, filial, promocaoService, pdvService);
    }

    private static async Task<Produto> CriarProdutoAsync(PdvDbContext db)
    {
        var departamento = new Departamento { Nome = "Alimentos" };
        var categoria = new Categoria { Nome = "Mercearia", Departamento = departamento };
        var subcategoria = new Subcategoria { Nome = "Grãos", Categoria = categoria };
        var produto = new Produto { Descricao = "Arroz", UnidadeMedida = "UN", Subcategoria = subcategoria };
        db.Produtos.Add(produto);
        await db.SaveChangesAsync();
        return produto;
    }

    private sealed record ContextoTeste(
        PdvDbContext Db,
        Guid EmpresaId,
        Guid UsuarioId,
        Filial Filial,
        PromocaoService PromocaoService,
        PdvService PdvService) : IAsyncDisposable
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
