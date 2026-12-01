using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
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

    private static async Task<ContextoTeste> CriarContextoAsync(bool comCaixaAberto)
    {
        var empresa = new Empresa { Codigo = "EMPRESA", RazaoSocial = "Empresa de teste", Cnpj = "12345678000199" };
        var filial = new Filial { EmpresaId = empresa.Id, Codigo = "01", Nome = "Matriz" };
        var perfil = new Perfil { EmpresaId = empresa.Id, Nome = "Operador", Tipo = TipoPerfil.Operador };
        var usuario = new Usuario { EmpresaId = empresa.Id, Nome = "Operador", Login = "operador", PerfilId = perfil.Id };
        var caixa = new Caixa { EmpresaId = empresa.Id, FilialId = filial.Id, Codigo = "01", Nome = "Balcão 1" };
        var permissao = new Permissao { Codigo = "caixa.consultar", Descricao = "Consultar caixas" };
        var usuarioAtual = new UsuarioAtualFalso(empresa.Id, usuario.Id);
        var opcoes = new DbContextOptionsBuilder<PdvDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString(), new InMemoryDatabaseRoot())
            .AddInterceptors(new AuditoriaInterceptor(usuarioAtual))
            .Options;
        var db = new PdvDbContext(opcoes, usuarioAtual);
        db.Empresas.Add(empresa);
        db.Filiais.Add(filial);
        db.Perfis.Add(perfil);
        db.Usuarios.Add(usuario);
        db.Caixas.Add(caixa);
        db.Permissoes.Add(permissao);
        db.PerfisPermissoes.Add(new PerfilPermissao
        {
            EmpresaId = empresa.Id, PerfilId = perfil.Id, PermissaoId = permissao.Id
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
        var service = new PdvService(db, usuarioAtual, new AutorizacaoPermissaoService(db), autenticacao);
        return new ContextoTeste(db, empresa, filial, caixa, service);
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
