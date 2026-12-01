using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using PDV.API.Servicos;
using PDV.Application;
using PDV.Domain;
using PDV.Infrastructure;
using Xunit;

namespace PDV.API.Tests;

public class CaixaServiceTests
{
    [Fact]
    public async Task AbrirCaixaRegistraOperadorHorarioEAuditoria()
    {
        var agora = new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
        await using var contexto = await CriarContextoAsync(agora);
        var caixa = await contexto.Servico.CriarAsync(
            contexto.Filial.Id, new CriarCaixaRequest("01", "Balcão 1"), CancellationToken.None);

        var aberto = await contexto.Servico.AbrirAsync(contexto.Filial.Id, caixa.Id, CancellationToken.None);

        Assert.True(aberto.Aberto);
        Assert.Equal(contexto.Usuario.Id, aberto.OperadorId);
        Assert.Equal("Operador", aberto.OperadorNome);
        Assert.Equal(agora.UtcDateTime, aberto.AbertoEmUtc);
        var operacao = await contexto.Db.OperacoesCaixa.SingleAsync();
        Assert.Equal(caixa.Id, operacao.CaixaId);
        Assert.Equal(contexto.Filial.Id, operacao.FilialId);
        Assert.Equal(contexto.Usuario.Id, operacao.UsuarioAberturaId);
        var registroAuditoria = await contexto.Db.Auditoria.SingleAsync(x => x.Entidade == nameof(OperacaoCaixa));
        Assert.Equal(contexto.Filial.Id, registroAuditoria.FilialId);
        Assert.Equal(contexto.Usuario.Id, registroAuditoria.UsuarioId);
    }

    [Fact]
    public async Task SegundoPedidoDeAberturaDoMesmoCaixaERejeitado()
    {
        await using var contexto = await CriarContextoAsync(DateTimeOffset.UtcNow);
        var caixa = await contexto.Servico.CriarAsync(
            contexto.Filial.Id, new CriarCaixaRequest("02", "Balcão 2"), CancellationToken.None);
        await contexto.Servico.AbrirAsync(contexto.Filial.Id, caixa.Id, CancellationToken.None);

        var erro = await Assert.ThrowsAsync<CaixaException>(() =>
            contexto.Servico.AbrirAsync(contexto.Filial.Id, caixa.Id, CancellationToken.None));

        Assert.Equal(409, erro.StatusCode);
        Assert.Single(await contexto.Db.OperacoesCaixa.ToListAsync());
    }

    [Fact]
    public async Task OperadorSemPermissaoNaoPodeConfigurarCaixa()
    {
        await using var contexto = await CriarContextoAsync(DateTimeOffset.UtcNow, concederConfiguracao: false);

        var erro = await Assert.ThrowsAsync<CaixaException>(() =>
            contexto.Servico.CriarAsync(
                contexto.Filial.Id, new CriarCaixaRequest("03", "Balcão 3"), CancellationToken.None));

        Assert.Equal(403, erro.StatusCode);
        Assert.Empty(await contexto.Db.Caixas.ToListAsync());
    }

    [Fact]
    public async Task CadastroRespeitaLimiteDeCaixasDaAssinatura()
    {
        await using var contexto = await CriarContextoAsync(DateTimeOffset.UtcNow, maxCaixas: 1);
        await contexto.Servico.CriarAsync(
            contexto.Filial.Id, new CriarCaixaRequest("01", "Balcão 1"), CancellationToken.None);

        var erro = await Assert.ThrowsAsync<CaixaException>(() =>
            contexto.Servico.CriarAsync(
                contexto.Filial.Id, new CriarCaixaRequest("02", "Balcão 2"), CancellationToken.None));

        Assert.Equal(409, erro.StatusCode);
        Assert.Single(await contexto.Db.Caixas.ToListAsync());
    }

    private static async Task<ContextoTeste> CriarContextoAsync(
        DateTimeOffset agora, bool concederConfiguracao = true, int maxCaixas = 2)
    {
        var empresa = new Empresa { Codigo = "EMPRESA", RazaoSocial = "Empresa de teste", Cnpj = "12345678000199" };
        var filial = new Filial { EmpresaId = empresa.Id, Codigo = "01", Nome = "Matriz" };
        var perfil = new Perfil { EmpresaId = empresa.Id, Nome = "Operador", Tipo = TipoPerfil.Operador };
        var usuario = new Usuario { EmpresaId = empresa.Id, Nome = "Operador", Login = "operador", PerfilId = perfil.Id };
        var permissaoConsultar = new Permissao { Codigo = "caixa.consultar", Descricao = "Consultar caixas" };
        var permissaoAbrir = new Permissao { Codigo = "caixa.abrir", Descricao = "Abrir caixas" };
        var permissaoConfigurar = new Permissao { Codigo = "caixa.configurar", Descricao = "Configurar caixas" };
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
        db.Assinaturas.Add(new Assinatura
        {
            EmpresaId = empresa.Id,
            PlanoId = Guid.NewGuid(),
            MaxFiliais = 1,
            MaxCaixas = maxCaixas,
            MaxUsuarios = 3
        });
        db.Permissoes.AddRange(permissaoConsultar, permissaoAbrir, permissaoConfigurar);
        db.PerfisPermissoes.AddRange(
            new PerfilPermissao { EmpresaId = empresa.Id, PerfilId = perfil.Id, PermissaoId = permissaoConsultar.Id },
            new PerfilPermissao { EmpresaId = empresa.Id, PerfilId = perfil.Id, PermissaoId = permissaoAbrir.Id });
        if (concederConfiguracao)
            db.PerfisPermissoes.Add(new PerfilPermissao
            {
                EmpresaId = empresa.Id, PerfilId = perfil.Id, PermissaoId = permissaoConfigurar.Id
            });
        db.UsuariosFiliais.Add(new UsuarioFilial
        {
            EmpresaId = empresa.Id, UsuarioId = usuario.Id, FilialId = filial.Id
        });
        await db.SaveChangesAsync();

        var service = new CaixaService(
            db, usuarioAtual, new AutorizacaoPermissaoService(db), new RelogioFalso(agora));
        return new ContextoTeste(db, filial, usuario, service);
    }

    private sealed record ContextoTeste(
        PdvDbContext Db, Filial Filial, Usuario Usuario, CaixaService Servico) : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => Db.DisposeAsync();
    }

    private sealed class UsuarioAtualFalso(Guid empresaId, Guid usuarioId) : IUsuarioAtual
    {
        public Guid? UsuarioId => usuarioId;
        public Guid? EmpresaId => empresaId;
        public Guid? FilialId => null;
    }

    private sealed class RelogioFalso(DateTimeOffset agora) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => agora;
    }
}
