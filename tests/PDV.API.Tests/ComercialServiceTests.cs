using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using PDV.API.Servicos;
using PDV.Application;
using PDV.Domain;
using PDV.Infrastructure;
using Xunit;

namespace PDV.API.Tests;

public class ComercialServiceTests
{
    [Fact]
    public async Task AtualizarCondicoesCalculaPrecoSugeridoEAuditaNaFilial()
    {
        await using var contexto = await CriarContextoAsync();
        var produto = await CriarProdutoAsync(contexto.Db);

        var salvo = await contexto.Comercial.AtualizarAsync(
            contexto.Filial.Id, produto.Id,
            new AtualizarCondicaoComercialRequest(10m, 9.5m, 50m, 14.99m), CancellationToken.None);

        Assert.Equal(15m, salvo.PrecoSugerido);
        Assert.Equal(14.99m, salvo.PrecoVenda);
        var auditoria = await contexto.Db.Auditoria.SingleAsync(x => x.Entidade == nameof(CondicaoComercialProduto));
        Assert.Equal(contexto.Filial.Id, auditoria.FilialId);
        Assert.Contains("CustoMedio", auditoria.ValoresPosteriores);
        Assert.Contains("PrecoVenda", auditoria.ValoresPosteriores);
    }

    [Fact]
    public async Task CondicoesComerciaisNaoPodemSerAcessadasEmFilialSemVinculo()
    {
        await using var contexto = await CriarContextoAsync();
        var filialSemVinculo = new Filial
        {
            EmpresaId = contexto.Db.Filiais.Select(x => x.EmpresaId).First(), Codigo = "02", Nome = "Filial sem vínculo"
        };
        contexto.Db.Filiais.Add(filialSemVinculo);
        await contexto.Db.SaveChangesAsync();

        var erro = await Assert.ThrowsAsync<ComercialException>(() =>
            contexto.Comercial.ListarProdutosAsync(filialSemVinculo.Id, CancellationToken.None));

        Assert.Equal(404, erro.StatusCode);
    }

    [Fact]
    public async Task PrecoMonetarioComMaisDeDuasCasasDecimaisERejeitado()
    {
        await using var contexto = await CriarContextoAsync();
        var produto = await CriarProdutoAsync(contexto.Db);

        var erro = await Assert.ThrowsAsync<ComercialException>(() =>
            contexto.Comercial.AtualizarAsync(contexto.Filial.Id, produto.Id,
                new AtualizarCondicaoComercialRequest(1.234m, null, null, null), CancellationToken.None));

        Assert.Equal(400, erro.StatusCode);
        Assert.Empty(await contexto.Db.CondicoesComerciaisProdutos.ToListAsync());
    }

    private static async Task<ContextoTeste> CriarContextoAsync()
    {
        var empresa = new Empresa { Codigo = "EMPRESA", RazaoSocial = "Empresa de teste", Cnpj = "12345678000199" };
        var filial = new Filial { EmpresaId = empresa.Id, Codigo = "01", Nome = "Matriz" };
        var perfil = new Perfil { EmpresaId = empresa.Id, Nome = "Administrador", Tipo = TipoPerfil.Administrador };
        var usuario = new Usuario { EmpresaId = empresa.Id, Nome = "Admin", Login = "admin", PerfilId = perfil.Id };
        var permissao = new Permissao { Codigo = "catalogo.gerenciar", Descricao = "Gerenciar catálogo" };
        var usuarioAtual = new UsuarioAtualFalso(empresa.Id, usuario.Id);
        var options = new DbContextOptionsBuilder<PdvDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString(), new InMemoryDatabaseRoot())
            .AddInterceptors(new AuditoriaInterceptor(usuarioAtual))
            .Options;
        var db = new PdvDbContext(options, usuarioAtual);
        db.Empresas.Add(empresa);
        db.Filiais.Add(filial);
        db.Perfis.Add(perfil);
        db.Usuarios.Add(usuario);
        db.Permissoes.Add(permissao);
        db.PerfisPermissoes.Add(new PerfilPermissao
        {
            EmpresaId = empresa.Id, PerfilId = perfil.Id, PermissaoId = permissao.Id
        });
        db.UsuariosFiliais.Add(new UsuarioFilial
        {
            EmpresaId = empresa.Id, UsuarioId = usuario.Id, FilialId = filial.Id
        });
        await db.SaveChangesAsync();
        var service = new ComercialService(db, usuarioAtual, new AutorizacaoPermissaoService(db));
        return new ContextoTeste(db, filial, service);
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

    private sealed record ContextoTeste(PdvDbContext Db, Filial Filial, ComercialService Comercial) : IAsyncDisposable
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
