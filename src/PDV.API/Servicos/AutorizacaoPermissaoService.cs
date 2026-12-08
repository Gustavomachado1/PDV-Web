using Microsoft.EntityFrameworkCore;
using PDV.Infrastructure;

namespace PDV.API.Servicos;

public sealed class AutorizacaoPermissaoService(PdvDbContext db)
{
    public async Task<bool> TemPermissaoAsync(
        Guid usuarioId, string codigo, CancellationToken cancellationToken)
    {
        var permissaoIndividual = await db.UsuariosPermissoes
            .Where(x => x.UsuarioId == usuarioId &&
                db.Permissoes.Any(p => p.Id == x.PermissaoId && p.Codigo == codigo))
            .Select(x => (bool?)x.Concedida)
            .SingleOrDefaultAsync(cancellationToken);

        if (permissaoIndividual is bool concedida)
            return concedida;

        var perfilId = await db.Usuarios
            .Where(x => x.Id == usuarioId)
            .Select(x => (Guid?)x.PerfilId)
            .SingleOrDefaultAsync(cancellationToken);

        return perfilId is Guid id && await db.PerfisPermissoes.AnyAsync(x =>
            x.PerfilId == id &&
            db.Permissoes.Any(p => p.Id == x.PermissaoId && p.Codigo == codigo),
            cancellationToken);
    }

    public async Task<HashSet<string>> ListarPermissoesEfetivasAsync(
        Guid usuarioId, CancellationToken cancellationToken)
    {
        var perfilId = await db.Usuarios
            .Where(x => x.Id == usuarioId)
            .Select(x => (Guid?)x.PerfilId)
            .SingleOrDefaultAsync(cancellationToken);
        var permissoes = perfilId is Guid id
            ? await ListarPermissoesDoPerfilAsync(id, cancellationToken)
            : [];
        var excecoes = await ListarExcecoesUsuarioAsync(usuarioId, cancellationToken);
        foreach (var excecao in excecoes)
        {
            if (excecao.Concedida)
                permissoes.Add(excecao.Codigo);
            else
                permissoes.Remove(excecao.Codigo);
        }
        return permissoes;
    }

    public async Task<HashSet<string>> ListarPermissoesDoPerfilAsync(
        Guid perfilId, CancellationToken cancellationToken)
        => (await (
            from vinculo in db.PerfisPermissoes.AsNoTracking()
            join permissao in db.Permissoes.AsNoTracking() on vinculo.PermissaoId equals permissao.Id
            where vinculo.PerfilId == perfilId
            select permissao.Codigo)
            .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.Ordinal);

    public async Task<bool> PerfilTemPermissaoAsync(
        Guid perfilId, string codigo, CancellationToken cancellationToken)
        => await (
            from vinculo in db.PerfisPermissoes
            join permissao in db.Permissoes on vinculo.PermissaoId equals permissao.Id
            where vinculo.PerfilId == perfilId && permissao.Codigo == codigo
            select vinculo.Id)
            .AnyAsync(cancellationToken);

    public async Task<List<PermissaoUsuarioEfetiva>> ListarExcecoesUsuarioAsync(
        Guid usuarioId, CancellationToken cancellationToken)
        => await (
            from excecao in db.UsuariosPermissoes.AsNoTracking()
            join permissao in db.Permissoes.AsNoTracking() on excecao.PermissaoId equals permissao.Id
            where excecao.UsuarioId == usuarioId
            select new PermissaoUsuarioEfetiva(permissao.Codigo, excecao.Concedida))
            .ToListAsync(cancellationToken);
}

public sealed record PermissaoUsuarioEfetiva(string Codigo, bool Concedida);
