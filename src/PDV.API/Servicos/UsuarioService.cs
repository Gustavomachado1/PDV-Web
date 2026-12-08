using System.Net.Mail;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using PDV.Application;
using PDV.Domain;
using PDV.Infrastructure;

namespace PDV.API.Servicos;

public sealed class UsuarioService(
    PdvDbContext db,
    IUsuarioAtual usuarioAtual,
    AutorizacaoPermissaoService autorizacao,
    IPasswordHasher<Usuario> passwordHasher,
    TimeProvider timeProvider)
{
    private const string PermissaoGerenciar = "usuarios.gerenciar";

    public async Task<UsuariosGestaoDto> ListarAsync(string? busca, CancellationToken ct)
    {
        await ExigirPermissaoAsync(ct);
        var query = db.Usuarios.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(busca))
        {
            var termo = busca.Trim();
            query = query.Where(x => x.Nome.Contains(termo) || x.Login.Contains(termo) ||
                (x.Email != null && x.Email.Contains(termo)));
        }

        var usuarios = await query.OrderBy(x => x.Nome)
            .Select(x => new UsuarioListaDto(x.Id, x.Nome, x.Login, x.Email, x.Status, x.PerfilId,
                x.Perfil!.Nome, x.Perfil.Tipo))
            .ToListAsync(ct);
        var ids = usuarios.Select(x => x.Id).ToArray();
        var filiaisPorUsuario = await (
            from vinculo in db.UsuariosFiliais.AsNoTracking()
            join filial in db.Filiais.AsNoTracking() on vinculo.FilialId equals filial.Id
            where ids.Contains(vinculo.UsuarioId)
            orderby filial.Nome
            select new { vinculo.UsuarioId, Filial = new FilialUsuarioDto(filial.Id, filial.Codigo, filial.Nome, filial.Ativa) })
            .ToListAsync(ct);
        var filiais = filiaisPorUsuario
            .GroupBy(x => x.UsuarioId)
            .ToDictionary(x => x.Key, x => (IReadOnlyList<FilialUsuarioDto>)x.Select(y => y.Filial).ToArray());

        var perfis = await db.Perfis.AsNoTracking().OrderBy(x => x.Nome).ToListAsync(ct);
        var permissoesPerfis = await (
            from vinculo in db.PerfisPermissoes.AsNoTracking()
            join permissao in db.Permissoes.AsNoTracking() on vinculo.PermissaoId equals permissao.Id
            where perfis.Select(x => x.Id).Contains(vinculo.PerfilId)
            select new { vinculo.PerfilId, PermissaoId = permissao.Id })
            .ToListAsync(ct);
        var permissoesPorPerfil = permissoesPerfis
            .GroupBy(x => x.PerfilId)
            .ToDictionary(x => x.Key, x => x.Select(y => y.PermissaoId).ToArray());
        var perfisDto = perfis.Select(x => new PerfilUsuarioDto(
            x.Id, x.Nome, x.Tipo, permissoesPorPerfil.GetValueOrDefault(x.Id, []))).ToArray();
        var catalogoPermissoes = await db.Permissoes.AsNoTracking()
            .OrderBy(x => x.Descricao)
            .Select(x => new PermissaoUsuarioDto(x.Id, x.Codigo, x.Descricao))
            .ToListAsync(ct);
        var opcoesFiliais = await db.Filiais.AsNoTracking().OrderBy(x => x.Nome)
            .Select(x => new FilialUsuarioDto(x.Id, x.Codigo, x.Nome, x.Ativa)).ToListAsync(ct);

        return new UsuariosGestaoDto(
            usuarios.Select(x => new UsuarioDto(x.Id, x.Nome, x.Login, x.Email, x.Status, x.PerfilId,
                x.PerfilNome, x.TipoPerfil, filiais.GetValueOrDefault(x.Id, []))).ToArray(),
            perfisDto,
            opcoesFiliais,
            catalogoPermissoes);
    }

    public async Task<UsuarioDto> SalvarAsync(UsuarioRequest? request, CancellationToken ct)
    {
        var (usuarioAtualId, empresaId) = await ExigirPermissaoAsync(ct);
        if (request is null)
            throw UsuarioException.Validacao("Informe os dados do usuário.", "usuario");

        var nome = request.Nome?.Trim();
        var login = request.Login?.Trim();
        var email = NormalizarEmail(request.Email);
        if (string.IsNullOrWhiteSpace(nome) || nome.Length > 200)
            throw UsuarioException.Validacao("Informe um nome com até 200 caracteres.", "nome");
        if (string.IsNullOrWhiteSpace(login) || login.Length > 100 || login.Any(char.IsControl))
            throw UsuarioException.Validacao("Informe um login válido com até 100 caracteres.", "login");
        if (!string.IsNullOrWhiteSpace(request.Email) && email is null)
            throw UsuarioException.Validacao("Informe um e-mail válido com até 200 caracteres.", "email");
        if (!Enum.IsDefined(typeof(StatusUsuario), request.Status))
            throw UsuarioException.Validacao("Selecione um status válido.", "status");

        var status = (StatusUsuario)request.Status;
        var senhaInformada = !string.IsNullOrEmpty(request.Senha);
        if ((request.Id is null && !senhaInformada) ||
            (senhaInformada && !SenhaValida(request.Senha!)))
            throw UsuarioException.Validacao(
                "A senha deve conter entre 12 e 1024 caracteres não controlados.", "senha");

        var usuario = request.Id is Guid id
            ? await db.Usuarios.SingleOrDefaultAsync(x => x.Id == id, ct)
            : null;
        if (request.Id is not null && usuario is null)
            throw UsuarioException.NaoEncontrado("Usuário não encontrado.");
        if (usuario is not null && usuario.Id == usuarioAtualId && status != StatusUsuario.Ativo)
            throw UsuarioException.Conflito("Não é possível bloquear ou inativar o próprio usuário.");
        if (await db.Usuarios.AnyAsync(x => x.Login == login && x.Id != request.Id, ct))
            throw UsuarioException.Conflito("Já existe um usuário com este login.");

        var perfil = await db.Perfis.SingleOrDefaultAsync(x => x.Id == request.PerfilId, ct);
        if (perfil is null)
            throw UsuarioException.Validacao("Selecione um perfil válido da empresa.", "perfilId");

        var filiaisIds = request.FiliaisIds?.Distinct().ToArray() ?? [];
        if (filiaisIds.Length == 0 || filiaisIds.Any(x => x == Guid.Empty))
            throw UsuarioException.Validacao("Vincule o usuário a pelo menos uma filial.", "filiaisIds");
        var quantidadeFiliaisValidas = await db.Filiais.CountAsync(x => filiaisIds.Contains(x.Id), ct);
        if (quantidadeFiliaisValidas != filiaisIds.Length)
            throw UsuarioException.Validacao("Uma ou mais filiais não pertencem à empresa.", "filiaisIds");

        if (usuario is null)
        {
            await ValidarLimiteContratadoAsync(ct);
            usuario = new Usuario { EmpresaId = empresaId };
            db.Usuarios.Add(usuario);
        }

        if (usuario.PerfilId != perfil.Id)
        {
            await ValidarPermissoesPerfilAsync(usuarioAtualId, usuario.Id, perfil.Id, ct);
            if (usuario.Id == usuarioAtualId &&
                !await autorizacao.PerfilTemPermissaoAsync(perfil.Id, PermissaoGerenciar, ct))
                throw UsuarioException.Conflito("Não é possível remover de si mesmo a permissão de gestão de usuários.");
        }

        usuario.Nome = nome;
        usuario.Login = login;
        usuario.Email = email;
        usuario.PerfilId = perfil.Id;
        usuario.Status = status;
        if (status == StatusUsuario.Ativo)
        {
            usuario.TentativasFalhas = 0;
            usuario.BloqueadoAteUtc = null;
        }
        else
        {
            var agora = timeProvider.GetUtcNow().UtcDateTime;
            var sessoesAtivas = await db.Sessoes
                .Where(x => x.UsuarioId == usuario.Id && x.EncerradaEmUtc == null)
                .ToListAsync(ct);
            foreach (var sessao in sessoesAtivas)
                sessao.EncerradaEmUtc = agora;
        }

        if (senhaInformada)
            usuario.SenhaHash = passwordHasher.HashPassword(usuario, request.Senha!);
        if (request.Pin is not null)
        {
            if (!PinValido(request.Pin))
                throw UsuarioException.Validacao("O PIN deve conter entre 4 e 8 dígitos.", "pin");
            usuario.PinHash = passwordHasher.HashPassword(usuario, request.Pin);
        }

        await AtualizarFiliaisAsync(usuario, filiaisIds, ct);
        await db.SaveChangesAsync(ct);

        var filiais = await (
            from vinculo in db.UsuariosFiliais.AsNoTracking()
            join filial in db.Filiais.AsNoTracking() on vinculo.FilialId equals filial.Id
            where vinculo.UsuarioId == usuario.Id
            orderby filial.Nome
            select new FilialUsuarioDto(filial.Id, filial.Codigo, filial.Nome, filial.Ativa))
            .ToListAsync(ct);

        return new UsuarioDto(usuario.Id, usuario.Nome, usuario.Login, usuario.Email, usuario.Status,
            usuario.PerfilId, perfil.Nome, perfil.Tipo, filiais);
    }

    public async Task RedefinirSenhaAsync(Guid usuarioId, RedefinirSenhaRequest? request, CancellationToken ct)
    {
        await ExigirPermissaoAsync(ct);
        if (request is null || !SenhaValida(request.Senha))
            throw UsuarioException.Validacao(
                "A nova senha deve conter entre 12 e 1024 caracteres não controlados.", "senha");

        var usuario = await db.Usuarios.SingleOrDefaultAsync(x => x.Id == usuarioId, ct)
            ?? throw UsuarioException.NaoEncontrado("Usuário não encontrado.");

        usuario.SenhaHash = passwordHasher.HashPassword(usuario, request.Senha);
        usuario.TentativasFalhas = 0;
        usuario.BloqueadoAteUtc = null;

        var agora = timeProvider.GetUtcNow().UtcDateTime;
        var sessoesAtivas = await db.Sessoes
            .Where(x => x.UsuarioId == usuario.Id && x.EncerradaEmUtc == null)
            .ToListAsync(ct);
        foreach (var sessao in sessoesAtivas)
            sessao.EncerradaEmUtc = agora;

        await db.SaveChangesAsync(ct);
    }

    public async Task RedefinirPinAsync(Guid usuarioId, RedefinirPinRequest? request, CancellationToken ct)
    {
        await ExigirPermissaoAsync(ct);
        if (request is null || !PinValido(request.Pin))
            throw UsuarioException.Validacao("O PIN deve conter entre 4 e 8 dígitos.", "pin");

        var usuario = await db.Usuarios.SingleOrDefaultAsync(x => x.Id == usuarioId, ct)
            ?? throw UsuarioException.NaoEncontrado("Usuário não encontrado.");
        usuario.PinHash = passwordHasher.HashPassword(usuario, request.Pin);
        await db.SaveChangesAsync(ct);
    }

    public async Task<PerfilUsuarioDto> SalvarPerfilAsync(PerfilRequest? request, CancellationToken ct)
    {
        var (usuarioAtualId, _) = await ExigirPermissaoAsync(ct);
        if (request is null)
            throw UsuarioException.Validacao("Informe os dados do perfil.", "perfil");

        var nome = request.Nome?.Trim();
        if (string.IsNullOrWhiteSpace(nome) || nome.Length > 200)
            throw UsuarioException.Validacao("Informe um nome com até 200 caracteres.", "nome");
        if (!Enum.IsDefined(typeof(TipoPerfil), request.Tipo))
            throw UsuarioException.Validacao("Selecione um tipo válido.", "tipo");

        var permissoesIds = request.PermissoesIds?.Distinct().ToArray() ?? [];
        if (permissoesIds.Any(x => x == Guid.Empty))
            throw UsuarioException.Validacao("Selecione permissões válidas.", "permissoesIds");

        var permissoes = await db.Permissoes.AsNoTracking()
            .Where(x => permissoesIds.Contains(x.Id))
            .ToListAsync(ct);
        if (permissoes.Count != permissoesIds.Length)
            throw UsuarioException.Validacao("Uma ou mais permissões não existem.", "permissoesIds");

        var permissoesSolicitante = await autorizacao.ListarPermissoesEfetivasAsync(usuarioAtualId, ct);
        var permissoesSolicitadas = permissoes.Select(x => x.Codigo).ToHashSet(StringComparer.Ordinal);
        if (!permissoesSolicitadas.IsSubsetOf(permissoesSolicitante))
            throw UsuarioException.Proibido("Você não pode criar ou alterar um perfil com permissões que não possui.");

        Perfil perfil;
        if (request.Id is Guid id)
        {
            perfil = await db.Perfis.SingleOrDefaultAsync(x => x.Id == id, ct)
                ?? throw UsuarioException.NaoEncontrado("Perfil não encontrado.");
        }
        else
        {
            perfil = new Perfil();
            perfil.EmpresaId = usuarioAtual.EmpresaId is Guid empresaId
                ? empresaId
                : throw UsuarioException.NaoAutenticado("A empresa da sessão não está disponível.");
            db.Perfis.Add(perfil);
        }

        if (await db.Perfis.AnyAsync(x => x.Id != perfil.Id && x.Nome == nome, ct))
            throw UsuarioException.Conflito("Já existe um perfil com este nome.");

        perfil.Nome = nome;
        perfil.Tipo = (TipoPerfil)request.Tipo;

        var perfilAtualUsuario = await db.Usuarios
            .Where(x => x.Id == usuarioAtualId)
            .Select(x => x.PerfilId)
            .SingleAsync(ct);
        if (perfil.Id == perfilAtualUsuario &&
            !permissoesSolicitadas.Contains(PermissaoGerenciar))
            throw UsuarioException.Conflito("Não é possível remover de seu próprio perfil a permissão de gestão de usuários.");

        var vinculos = await db.PerfisPermissoes
            .Where(x => x.PerfilId == perfil.Id)
            .ToListAsync(ct);
        db.PerfisPermissoes.RemoveRange(vinculos);
        db.PerfisPermissoes.AddRange(permissoesIds.Select(permissaoId => new PerfilPermissao
        {
            EmpresaId = perfil.EmpresaId,
            PerfilId = perfil.Id,
            PermissaoId = permissaoId
        }));

        await db.SaveChangesAsync(ct);
        return new PerfilUsuarioDto(perfil.Id, perfil.Nome, perfil.Tipo, permissoesIds);
    }

    private async Task<(Guid UsuarioId, Guid EmpresaId)> ExigirPermissaoAsync(CancellationToken ct)
    {
        var usuarioId = usuarioAtual.UsuarioId is Guid id && id != Guid.Empty
            ? id
            : throw UsuarioException.NaoAutenticado("A sessão do usuário não está disponível.");
        var empresaId = usuarioAtual.EmpresaId is Guid idEmpresa && idEmpresa != Guid.Empty
            ? idEmpresa
            : throw UsuarioException.NaoAutenticado("A empresa da sessão não está disponível.");
        if (!await autorizacao.TemPermissaoAsync(usuarioId, PermissaoGerenciar, ct))
            throw UsuarioException.Proibido("Seu usuário não tem permissão para gerenciar usuários.");
        return (usuarioId, empresaId);
    }

    private async Task ValidarPermissoesPerfilAsync(
        Guid solicitanteId, Guid usuarioAlvoId, Guid perfilId, CancellationToken ct)
    {
        var permissoesSolicitante = await autorizacao.ListarPermissoesEfetivasAsync(solicitanteId, ct);
        var permissoesAlvo = await autorizacao.ListarPermissoesDoPerfilAsync(perfilId, ct);
        if (usuarioAlvoId != Guid.Empty)
        {
            var excecoes = await autorizacao.ListarExcecoesUsuarioAsync(usuarioAlvoId, ct);
            foreach (var excecao in excecoes)
            {
                if (excecao.Concedida)
                    permissoesAlvo.Add(excecao.Codigo);
                else
                    permissoesAlvo.Remove(excecao.Codigo);
            }
        }

        if (!permissoesAlvo.IsSubsetOf(permissoesSolicitante))
            throw UsuarioException.Proibido("Você não pode atribuir um perfil com permissões que não possui.");
    }

    private async Task ValidarLimiteContratadoAsync(CancellationToken ct)
    {
        var limitesAtivos = await db.Assinaturas.AsNoTracking()
            .Where(x => x.Situacao == SituacaoAssinatura.Ativa)
            .Select(x => x.MaxUsuarios)
            .ToListAsync(ct);
        if (limitesAtivos.Count != 1 || limitesAtivos[0] < 0)
            throw UsuarioException.Conflito("Não foi possível validar o limite de usuários da assinatura ativa.");

        if (await db.Usuarios.CountAsync(ct) >= limitesAtivos[0])
            throw UsuarioException.Conflito("O limite de usuários contratado para esta empresa foi atingido.");
    }

    private async Task AtualizarFiliaisAsync(Usuario usuario, IReadOnlyCollection<Guid> filiaisIds, CancellationToken ct)
    {
        var existentes = await db.UsuariosFiliais.Where(x => x.UsuarioId == usuario.Id).ToListAsync(ct);
        var paraRemover = existentes.Where(x => !filiaisIds.Contains(x.FilialId)).ToArray();
        db.UsuariosFiliais.RemoveRange(paraRemover);
        var atuais = existentes.Select(x => x.FilialId).ToHashSet();
        db.UsuariosFiliais.AddRange(filiaisIds
            .Where(x => !atuais.Contains(x))
            .Select(x => new UsuarioFilial
            {
                EmpresaId = usuario.EmpresaId,
                UsuarioId = usuario.Id,
                FilialId = x
            }));
    }

    private static string? NormalizarEmail(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor))
            return null;
        var email = valor.Trim();
        return email.Length <= 200 &&
               MailAddress.TryCreate(email, out var endereco) &&
               string.Equals(endereco.Address, email, StringComparison.OrdinalIgnoreCase)
            ? email.ToLowerInvariant()
            : null;
    }

    private static bool SenhaValida(string senha)
        => !string.IsNullOrWhiteSpace(senha) && senha.Length is >= 12 and <= 1024 &&
           !senha.Any(char.IsControl);

    private static bool PinValido(string pin)
        => pin.Length is >= 4 and <= 8 && pin.All(char.IsAsciiDigit);

    private sealed record UsuarioListaDto(
        Guid Id, string Nome, string Login, string? Email, StatusUsuario Status, Guid PerfilId,
        string PerfilNome, TipoPerfil TipoPerfil);
}

public sealed record UsuarioRequest(
    Guid? Id,
    string Nome,
    string Login,
    string? Email,
    string? Senha,
    Guid PerfilId,
    IReadOnlyList<Guid>? FiliaisIds,
    int Status = (int)StatusUsuario.Ativo,
    string? Pin = null);

public sealed record RedefinirSenhaRequest(string Senha);
public sealed record RedefinirPinRequest(string Pin);

public sealed record PerfilRequest(
    Guid? Id,
    string Nome,
    int Tipo,
    IReadOnlyList<Guid>? PermissoesIds);

public sealed record UsuarioDto(
    Guid Id, string Nome, string Login, string? Email, StatusUsuario Status, Guid PerfilId,
    string PerfilNome, TipoPerfil TipoPerfil, IReadOnlyList<FilialUsuarioDto> Filiais);

public sealed record PerfilUsuarioDto(Guid Id, string Nome, TipoPerfil Tipo, IReadOnlyList<Guid> PermissoesIds);
public sealed record PermissaoUsuarioDto(Guid Id, string Codigo, string Descricao);
public sealed record FilialUsuarioDto(Guid Id, string Codigo, string Nome, bool Ativa);
public sealed record UsuariosGestaoDto(
    IReadOnlyList<UsuarioDto> Usuarios,
    IReadOnlyList<PerfilUsuarioDto> Perfis,
    IReadOnlyList<FilialUsuarioDto> Filiais,
    IReadOnlyList<PermissaoUsuarioDto> Permissoes);

public sealed class UsuarioException(int statusCode, string mensagem, string campo = "usuario") : Exception(mensagem)
{
    public int StatusCode { get; } = statusCode;
    public string Campo { get; } = campo;

    public static UsuarioException Validacao(string mensagem, string campo = "usuario") => new(400, mensagem, campo);
    public static UsuarioException NaoAutenticado(string mensagem) => new(401, mensagem);
    public static UsuarioException Proibido(string mensagem) => new(403, mensagem);
    public static UsuarioException NaoEncontrado(string mensagem) => new(404, mensagem);
    public static UsuarioException Conflito(string mensagem) => new(409, mensagem);
}
