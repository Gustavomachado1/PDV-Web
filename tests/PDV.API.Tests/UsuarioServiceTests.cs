using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using PDV.API.Servicos;
using PDV.Application;
using PDV.Domain;
using PDV.Infrastructure;
using Xunit;

namespace PDV.API.Tests;

public class UsuarioServiceTests
{
    [Fact]
    public async Task CadastroArmazenaHashEFilialSemExporCredenciais()
    {
        await using var contexto = await CriarContextoAsync();
        const string senha = "SenhaSegura123!";
        var usuario = await contexto.Servico.SalvarAsync(
            new UsuarioRequest(null, "Novo Operador", "novo.operador", "novo@example.com", senha,
                contexto.PerfilOperador.Id, [contexto.Filial.Id]),
            CancellationToken.None);

        var registro = await contexto.Db.Usuarios.SingleAsync(x => x.Id == usuario.Id);
        Assert.NotEqual(senha, registro.SenhaHash);
        Assert.Equal(PasswordVerificationResult.Success,
            contexto.PasswordHasher.VerifyHashedPassword(registro, registro.SenhaHash, senha));
        Assert.Equal("Novo Operador", usuario.Nome);
        Assert.Equal(contexto.PerfilOperador.Id, usuario.PerfilId);
        Assert.Equal(contexto.Filial.Id, Assert.Single(usuario.Filiais).Id);
        Assert.DoesNotContain("SenhaHash", typeof(UsuarioDto).GetProperties().Select(x => x.Name));
    }

    [Fact]
    public async Task UsuarioSemPermissaoNaoPodeGerenciarContas()
    {
        await using var contexto = await CriarContextoAsync(atorAdministrador: false, atorPodeGerenciar: false);

        var erro = await Assert.ThrowsAsync<UsuarioException>(() => contexto.Servico.SalvarAsync(
            new UsuarioRequest(null, "Outro", "outro", null, "SenhaSegura123!",
                contexto.PerfilOperador.Id, [contexto.Filial.Id]),
            CancellationToken.None));

        Assert.Equal(403, erro.StatusCode);
        Assert.Single(await contexto.Db.Usuarios.ToListAsync());
    }

    [Fact]
    public async Task NaoPermiteAtribuirPerfilComPermissoesQueOOperadorNaoPossui()
    {
        await using var contexto = await CriarContextoAsync(atorAdministrador: false);

        var erro = await Assert.ThrowsAsync<UsuarioException>(() => contexto.Servico.SalvarAsync(
            new UsuarioRequest(null, "Outro", "outro", null, "SenhaSegura123!",
                contexto.PerfilAdministrador.Id, [contexto.Filial.Id]),
            CancellationToken.None));

        Assert.Equal(403, erro.StatusCode);
        Assert.Single(await contexto.Db.Usuarios.ToListAsync());
    }

    [Fact]
    public async Task FilialDeOutraEmpresaNaoPodeSerVinculada()
    {
        await using var contexto = await CriarContextoAsync();
        var outraEmpresa = new Empresa
        {
            Codigo = "OUTRA",
            RazaoSocial = "Outra Empresa",
            Cnpj = "98765432000199"
        };
        var filialEstrangeira = new Filial
        {
            EmpresaId = outraEmpresa.Id,
            Codigo = "02",
            Nome = "Outra filial"
        };
        contexto.Db.Empresas.Add(outraEmpresa);
        contexto.Db.Filiais.Add(filialEstrangeira);
        await contexto.Db.SaveChangesAsync();

        var erro = await Assert.ThrowsAsync<UsuarioException>(() => contexto.Servico.SalvarAsync(
            new UsuarioRequest(null, "Outro", "outro", null, "SenhaSegura123!",
                contexto.PerfilOperador.Id, [filialEstrangeira.Id]),
            CancellationToken.None));

        Assert.Equal(400, erro.StatusCode);
        Assert.Single(await contexto.Db.Usuarios.ToListAsync());
    }

    [Fact]
    public async Task BloquearUsuarioEncerraSessoesAtivas()
    {
        await using var contexto = await CriarContextoAsync();
        var alvo = new Usuario
        {
            EmpresaId = contexto.Empresa.Id,
            Nome = "Operador",
            Login = "operador",
            SenhaHash = "hash",
            PerfilId = contexto.PerfilOperador.Id
        };
        var sessao = new Sessao
        {
            EmpresaId = contexto.Empresa.Id,
            UsuarioId = alvo.Id,
            TokenHash = "token-hash",
            ExpiraEmUtc = DateTime.UtcNow.AddHours(1)
        };
        contexto.Db.Usuarios.Add(alvo);
        contexto.Db.Sessoes.Add(sessao);
        contexto.Db.UsuariosFiliais.Add(new UsuarioFilial
        {
            EmpresaId = contexto.Empresa.Id,
            UsuarioId = alvo.Id,
            FilialId = contexto.Filial.Id
        });
        await contexto.Db.SaveChangesAsync();

        await contexto.Servico.SalvarAsync(
            new UsuarioRequest(alvo.Id, alvo.Nome, alvo.Login, null, null,
                contexto.PerfilOperador.Id, [contexto.Filial.Id], (int)StatusUsuario.Bloqueado),
            CancellationToken.None);

        Assert.NotNull((await contexto.Db.Sessoes.SingleAsync(x => x.Id == sessao.Id)).EncerradaEmUtc);
        Assert.Equal(StatusUsuario.Bloqueado,
            (await contexto.Db.Usuarios.SingleAsync(x => x.Id == alvo.Id)).Status);
    }

    [Fact]
    public async Task EdicaoAtualizaFiliaisEReativaContaComNovaSenha()
    {
        await using var contexto = await CriarContextoAsync();
        var filialSecundaria = new Filial
        {
            EmpresaId = contexto.Empresa.Id,
            Codigo = "02",
            Nome = "Filial secundária"
        };
        var alvo = new Usuario
        {
            EmpresaId = contexto.Empresa.Id,
            Nome = "Operador",
            Login = "operador",
            SenhaHash = "hash-antigo",
            PerfilId = contexto.PerfilOperador.Id,
            Status = StatusUsuario.Inativo,
            TentativasFalhas = 4,
            BloqueadoAteUtc = DateTime.UtcNow.AddMinutes(10)
        };
        contexto.Db.Filiais.Add(filialSecundaria);
        contexto.Db.Usuarios.Add(alvo);
        contexto.Db.UsuariosFiliais.Add(new UsuarioFilial
        {
            EmpresaId = contexto.Empresa.Id,
            UsuarioId = alvo.Id,
            FilialId = contexto.Filial.Id
        });
        await contexto.Db.SaveChangesAsync();

        const string novaSenha = "NovaSenhaSegura123!";
        await contexto.Servico.SalvarAsync(
            new UsuarioRequest(alvo.Id, "Operador atualizado", alvo.Login, null, novaSenha,
                contexto.PerfilOperador.Id, [filialSecundaria.Id], (int)StatusUsuario.Ativo),
            CancellationToken.None);

        var usuarioAtualizado = await contexto.Db.Usuarios.SingleAsync(x => x.Id == alvo.Id);
        Assert.Equal("Operador atualizado", usuarioAtualizado.Nome);
        Assert.Equal(StatusUsuario.Ativo, usuarioAtualizado.Status);
        Assert.Equal(0, usuarioAtualizado.TentativasFalhas);
        Assert.Null(usuarioAtualizado.BloqueadoAteUtc);
        Assert.Equal(PasswordVerificationResult.Success,
            contexto.PasswordHasher.VerifyHashedPassword(usuarioAtualizado, usuarioAtualizado.SenhaHash, novaSenha));
        Assert.Equal(filialSecundaria.Id,
            Assert.Single(await contexto.Db.UsuariosFiliais
                .Where(x => x.UsuarioId == alvo.Id).Select(x => x.FilialId).ToListAsync()));
    }

    [Fact]
    public async Task CadastroRespeitaLimiteContratadoDeUsuarios()
    {
        await using var contexto = await CriarContextoAsync(maxUsuarios: 1);

        var erro = await Assert.ThrowsAsync<UsuarioException>(() => contexto.Servico.SalvarAsync(
            new UsuarioRequest(null, "Novo", "novo", null, "SenhaSegura123!",
                contexto.PerfilOperador.Id, [contexto.Filial.Id]),
            CancellationToken.None));

        Assert.Equal(409, erro.StatusCode);
        Assert.Single(await contexto.Db.Usuarios.ToListAsync());
    }

    [Fact]
    public async Task CriaPerfilComPermissoesPermitidasAoAtor()
    {
        await using var contexto = await CriarContextoAsync();
        var permissaoGerenciar = await contexto.Db.Permissoes
            .SingleAsync(x => x.Codigo == "usuarios.gerenciar");

        var perfil = await contexto.Servico.SalvarPerfilAsync(
            new PerfilRequest(null, "Gestor personalizado", (int)TipoPerfil.Personalizado,
                [permissaoGerenciar.Id]),
            CancellationToken.None);

        var registro = await contexto.Db.Perfis.SingleAsync(x => x.Id == perfil.Id);
        Assert.Equal("Gestor personalizado", registro.Nome);
        Assert.Equal(TipoPerfil.Personalizado, registro.Tipo);
        Assert.Equal(permissaoGerenciar.Id,
            Assert.Single(await contexto.Db.PerfisPermissoes
                .Where(x => x.PerfilId == perfil.Id)
                .Select(x => x.PermissaoId)
                .ToListAsync()));
    }

    [Fact]
    public async Task NaoPermitePerfilConcederPermissaoNaoPossuidaPeloAtor()
    {
        await using var contexto = await CriarContextoAsync(atorAdministrador: false);
        var permissaoPrivilegiada = await contexto.Db.Permissoes
            .SingleAsync(x => x.Codigo == "estoque.configurar");

        var erro = await Assert.ThrowsAsync<UsuarioException>(() => contexto.Servico.SalvarPerfilAsync(
            new PerfilRequest(null, "Perfil indevido", (int)TipoPerfil.Personalizado,
                [permissaoPrivilegiada.Id]),
            CancellationToken.None));

        Assert.Equal(403, erro.StatusCode);
        Assert.DoesNotContain(await contexto.Db.Perfis.ToListAsync(), x => x.Nome == "Perfil indevido");
    }

    [Fact]
    public async Task NaoPermiteRemoverGestaoDeUsuariosDoProprioPerfil()
    {
        await using var contexto = await CriarContextoAsync();
        var permissao = await contexto.Db.Permissoes
            .SingleAsync(x => x.Codigo == "estoque.configurar");
        var perfilAdministrador = await contexto.Db.Perfis
            .SingleAsync(x => x.Tipo == TipoPerfil.Administrador);

        var erro = await Assert.ThrowsAsync<UsuarioException>(() => contexto.Servico.SalvarPerfilAsync(
            new PerfilRequest(perfilAdministrador.Id, perfilAdministrador.Nome,
                (int)TipoPerfil.Administrador, [permissao.Id]),
            CancellationToken.None));

        Assert.Equal(409, erro.StatusCode);
    }

    [Fact]
    public async Task AdministradorPodeRedefinirSenhaLimparBloqueioEEncerrarSessoes()
    {
        await using var contexto = await CriarContextoAsync();
        var alvo = new Usuario
        {
            EmpresaId = contexto.Empresa.Id,
            Nome = "Operador",
            Login = "operador",
            SenhaHash = "hash-antigo",
            PerfilId = contexto.PerfilOperador.Id,
            TentativasFalhas = 5,
            BloqueadoAteUtc = DateTime.UtcNow.AddMinutes(10)
        };
        var sessao = new Sessao
        {
            EmpresaId = contexto.Empresa.Id,
            UsuarioId = alvo.Id,
            TokenHash = "token-hash",
            ExpiraEmUtc = DateTime.UtcNow.AddHours(1)
        };
        contexto.Db.Usuarios.Add(alvo);
        contexto.Db.Sessoes.Add(sessao);
        await contexto.Db.SaveChangesAsync();

        await contexto.Servico.RedefinirSenhaAsync(
            alvo.Id,
            new RedefinirSenhaRequest("NovaSenhaAdministrativa123!"),
            CancellationToken.None);

        var atualizado = await contexto.Db.Usuarios.SingleAsync(x => x.Id == alvo.Id);
        Assert.Equal(0, atualizado.TentativasFalhas);
        Assert.Null(atualizado.BloqueadoAteUtc);
        Assert.Equal(PasswordVerificationResult.Success,
            contexto.PasswordHasher.VerifyHashedPassword(
                atualizado, atualizado.SenhaHash, "NovaSenhaAdministrativa123!"));
        Assert.NotNull((await contexto.Db.Sessoes.SingleAsync(x => x.Id == sessao.Id)).EncerradaEmUtc);
    }

    [Fact]
    public async Task RedefinicaoRejeitaSenhaForaDaPolitica()
    {
        await using var contexto = await CriarContextoAsync();
        var alvo = await contexto.Db.Usuarios
            .Where(x => x.Login == "gestor")
            .SingleAsync();

        var erro = await Assert.ThrowsAsync<UsuarioException>(() =>
            contexto.Servico.RedefinirSenhaAsync(
                alvo.Id,
                new RedefinirSenhaRequest("curta"),
                CancellationToken.None));

        Assert.Equal(400, erro.StatusCode);
        Assert.Equal("senha", erro.Campo);
    }

    [Fact]
    public async Task UsuarioSemPermissaoNaoPodeRedefinirSenha()
    {
        await using var contexto = await CriarContextoAsync(atorAdministrador: false, atorPodeGerenciar: false);
        var alvo = await contexto.Db.Usuarios
            .Where(x => x.Login == "gestor")
            .SingleAsync();

        var erro = await Assert.ThrowsAsync<UsuarioException>(() =>
            contexto.Servico.RedefinirSenhaAsync(
                alvo.Id,
                new RedefinirSenhaRequest("NovaSenhaAdministrativa123!"),
                CancellationToken.None));

        Assert.Equal(403, erro.StatusCode);
    }

    [Fact]
    public async Task AdministradorPodeDefinirPinArmazenadoComoHash()
    {
        await using var contexto = await CriarContextoAsync();
        var alvo = await contexto.Db.Usuarios
            .Where(x => x.Login == "gestor")
            .SingleAsync();

        await contexto.Servico.RedefinirPinAsync(
            alvo.Id,
            new RedefinirPinRequest("4829"),
            CancellationToken.None);

        var atualizado = await contexto.Db.Usuarios.SingleAsync(x => x.Id == alvo.Id);
        Assert.NotEqual("4829", atualizado.PinHash);
        Assert.Equal(PasswordVerificationResult.Success,
            contexto.PasswordHasher.VerifyHashedPassword(atualizado, atualizado.PinHash!, "4829"));
    }

    [Fact]
    public async Task RedefinicaoRejeitaPinNaoNumerico()
    {
        await using var contexto = await CriarContextoAsync();
        var alvo = await contexto.Db.Usuarios
            .Where(x => x.Login == "gestor")
            .SingleAsync();

        var erro = await Assert.ThrowsAsync<UsuarioException>(() =>
            contexto.Servico.RedefinirPinAsync(
                alvo.Id,
                new RedefinirPinRequest("12AB"),
                CancellationToken.None));

        Assert.Equal(400, erro.StatusCode);
        Assert.Equal("pin", erro.Campo);
    }

    private static async Task<ContextoTeste> CriarContextoAsync(
        bool atorAdministrador = true, bool atorPodeGerenciar = true, int maxUsuarios = 10)
    {
        var empresa = new Empresa { Codigo = "EMPRESA", RazaoSocial = "Empresa de teste", Cnpj = "12345678000199" };
        var filial = new Filial { EmpresaId = empresa.Id, Codigo = "01", Nome = "Matriz" };
        var perfilAdministrador = new Perfil
        {
            EmpresaId = empresa.Id,
            Nome = "Administrador",
            Tipo = TipoPerfil.Administrador
        };
        var perfilOperador = new Perfil
        {
            EmpresaId = empresa.Id,
            Nome = "Operador",
            Tipo = TipoPerfil.Operador
        };
        var ator = new Usuario
        {
            EmpresaId = empresa.Id,
            Nome = "Gestor",
            Login = "gestor",
            SenhaHash = "hash",
            PerfilId = atorAdministrador ? perfilAdministrador.Id : perfilOperador.Id
        };
        var permissaoGerenciar = new Permissao
        {
            Codigo = "usuarios.gerenciar",
            Descricao = "Gerenciar usuários"
        };
        var permissaoPrivilegiada = new Permissao
        {
            Codigo = "estoque.configurar",
            Descricao = "Configurar estoque"
        };
        var atual = new UsuarioAtualFalso(empresa.Id, ator.Id);
        var options = new DbContextOptionsBuilder<PdvDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString(), new InMemoryDatabaseRoot())
            .Options;
        var db = new PdvDbContext(options, atual);
        db.Empresas.Add(empresa);
        db.Filiais.Add(filial);
        db.Perfis.AddRange(perfilAdministrador, perfilOperador);
        db.Usuarios.Add(ator);
        db.Permissoes.AddRange(permissaoGerenciar, permissaoPrivilegiada);
        if (atorAdministrador || atorPodeGerenciar)
            db.PerfisPermissoes.Add(new PerfilPermissao
            {
                EmpresaId = empresa.Id,
                PerfilId = perfilOperador.Id,
                PermissaoId = permissaoGerenciar.Id
            });
        db.PerfisPermissoes.AddRange(
            new PerfilPermissao
            {
                EmpresaId = empresa.Id,
                PerfilId = perfilAdministrador.Id,
                PermissaoId = permissaoGerenciar.Id
            },
            new PerfilPermissao
            {
                EmpresaId = empresa.Id,
                PerfilId = perfilAdministrador.Id,
                PermissaoId = permissaoPrivilegiada.Id
            });
        if (atorAdministrador && atorPodeGerenciar)
            db.PerfisPermissoes.Add(new PerfilPermissao
            {
                EmpresaId = empresa.Id,
                PerfilId = perfilOperador.Id,
                PermissaoId = permissaoPrivilegiada.Id
            });
        db.UsuariosFiliais.Add(new UsuarioFilial
        {
            EmpresaId = empresa.Id,
            UsuarioId = ator.Id,
            FilialId = filial.Id
        });
        db.Assinaturas.Add(new Assinatura
        {
            EmpresaId = empresa.Id,
            PlanoId = Guid.NewGuid(),
            MaxFiliais = 1,
            MaxCaixas = 2,
            MaxUsuarios = maxUsuarios,
            Situacao = SituacaoAssinatura.Ativa
        });
        await db.SaveChangesAsync();

        var passwordHasher = new PasswordHasher<Usuario>();
        var service = new UsuarioService(
            db, atual, new AutorizacaoPermissaoService(db), passwordHasher, TimeProvider.System);
        return new ContextoTeste(
            db, service, empresa, filial, perfilAdministrador, perfilOperador, passwordHasher);
    }

    private sealed record ContextoTeste(
        PdvDbContext Db,
        UsuarioService Servico,
        Empresa Empresa,
        Filial Filial,
        Perfil PerfilAdministrador,
        Perfil PerfilOperador,
        IPasswordHasher<Usuario> PasswordHasher) : IAsyncDisposable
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
