using Microsoft.EntityFrameworkCore;
using PDV.Application;
using PDV.Domain;
using PDV.Infrastructure;

namespace PDV.API.Servicos;

public sealed class ClienteService(PdvDbContext db, IUsuarioAtual atual, AutorizacaoPermissaoService autorizacao)
{
    public async Task<IReadOnlyList<ClienteDto>> ListarAsync(string? busca, CancellationToken ct)
    {
        await ExigirPermissaoAsync("clientes.consultar", ct);
        var query = db.Clientes.AsNoTracking().Where(x => x.Ativo);
        if (!string.IsNullOrWhiteSpace(busca))
        {
            var termo = busca.Trim();
            var documento = NormalizarDocumento(termo);
            query = query.Where(x => x.Nome.Contains(termo) || (documento != null && x.Documento == documento));
        }
        return await query.OrderBy(x => x.Nome).Take(50)
            .Select(x => new ClienteDto(x.Id, x.Nome, x.Documento, x.Telefone, x.Email, x.SaldoCredito, x.Ativo)).ToListAsync(ct);
    }

    public async Task<ClienteDto> SalvarAsync(ClienteRequest? request, CancellationToken ct)
    {
        var usuarioId = await ExigirPermissaoAsync("clientes.gerenciar", ct);
        if (request is null || string.IsNullOrWhiteSpace(request.Nome) || request.Nome.Trim().Length > 160)
            throw new ClienteException(400, "Informe um nome de atÃ© 160 caracteres.", "nome");
        var documento = NormalizarDocumento(request.Documento);
        if (!string.IsNullOrWhiteSpace(request.Documento) && (documento is null || !DocumentoValido(documento)))
            throw new ClienteException(400, "Informe CPF ou CNPJ vÃ¡lido, somente com nÃºmeros.", "documento");
        var telefone = string.IsNullOrWhiteSpace(request.Telefone) ? null : request.Telefone.Trim();
        var email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim().ToLowerInvariant();
        if (telefone?.Length > 20 || email?.Length > 254 || (email is not null && !email.Contains('@')))
            throw new ClienteException(400, "Confira telefone e e-mail.", "contato");
        if (documento is not null && await db.Clientes.AnyAsync(x => x.Documento == documento && x.Id != request.Id, ct))
            throw new ClienteException(409, "JÃ¡ existe cliente com este CPF/CNPJ.", "documento");
        var cliente = request.Id is Guid id ? await db.Clientes.SingleOrDefaultAsync(x => x.Id == id, ct) : null;
        if (request.Id is not null && cliente is null) throw new ClienteException(404, "Cliente nÃ£o encontrado.");
        if (cliente is null)
        {
            cliente = new Cliente { EmpresaId = atual.EmpresaId!.Value };
            db.Clientes.Add(cliente);
        }
        cliente.Nome = request.Nome.Trim(); cliente.Documento = documento;
        cliente.Telefone = telefone; cliente.Email = email; cliente.Ativo = request.Ativo;
        await db.SaveChangesAsync(ct);
        return new ClienteDto(cliente.Id, cliente.Nome, cliente.Documento, cliente.Telefone, cliente.Email,
            cliente.SaldoCredito, cliente.Ativo);
    }

    public async Task<IReadOnlyList<CompraClienteDto>> HistoricoAsync(Guid id, CancellationToken ct)
    {
        await ExigirPermissaoAsync("clientes.consultar", ct);
        return await db.Vendas.AsNoTracking().Where(x => x.ClienteId == id &&
                (x.Status == StatusVenda.Finalizada || x.Status == StatusVenda.Cancelada))
            .OrderByDescending(x => x.FinalizadaEmUtc).Take(100)
            .Select(x => new CompraClienteDto(x.Id, x.FinalizadaEmUtc, x.Status,
                db.ItensVenda.Where(i => i.VendaId == x.Id && !i.Removido).Sum(i => (decimal?)i.Subtotal) ?? 0m))
            .ToListAsync(ct);
    }

    private async Task<Guid> ExigirPermissaoAsync(string permissao, CancellationToken ct)
    {
        var id = atual.UsuarioId is Guid uid && uid != Guid.Empty ? uid : throw new ClienteException(401, "SessÃ£o invÃ¡lida.");
        if (!await autorizacao.TemPermissaoAsync(id, permissao, ct)) throw new ClienteException(403, "Seu usuÃ¡rio nÃ£o tem permissÃ£o para esta operaÃ§Ã£o.");
        return id;
    }
    internal static string? NormalizarDocumento(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;
        if (valor.Any(c => !char.IsDigit(c) && !char.IsWhiteSpace(c) && c is not ('.' or '-' or '/' or '(' or ')')))
            return null;
        var digitos = new string(valor.Where(char.IsDigit).ToArray());
        return digitos.Length is 11 or 14 ? digitos : null;
    }
    private static bool DocumentoValido(string documento)
    {
        if (documento.Distinct().Count() == 1) return false;
        if (documento.Length == 11)
        {
            var numeros = documento.Select(c => c - '0').ToArray();
            var primeiro = (Enumerable.Range(0, 9).Sum(i => numeros[i] * (10 - i)) * 10) % 11 % 10;
            var segundo = (Enumerable.Range(0, 10).Sum(i => numeros[i] * (11 - i)) * 10) % 11 % 10;
            return numeros[9] == primeiro && numeros[10] == segundo;
        }
        if (documento.Length == 14)
        {
            var numeros = documento.Select(c => c - '0').ToArray();
            static int Digito(int[] n, int limite, int inicio)
            {
                var pesos = Enumerable.Range(0, limite).Select(i =>
                {
                    var peso = inicio - i;
                    while (peso < 2) peso += 8;
                    return peso;
                }).ToArray();
                var resto = Enumerable.Range(0, limite).Sum(i => n[i] * pesos[i]) % 11;
                return resto < 2 ? 0 : 11 - resto;
            }
            var primeiro = Digito(numeros, 12, 5);
            numeros[12] = primeiro;
            return numeros[13] == Digito(numeros, 13, 6);
        }
        return false;
    }
}

public sealed record ClienteRequest(Guid? Id, string Nome, string? Documento, string? Telefone, string? Email, bool Ativo = true);
public sealed record ClienteDto(Guid Id, string Nome, string? Documento, string? Telefone, string? Email,
    decimal SaldoCredito, bool Ativo);
public sealed record CompraClienteDto(Guid VendaId, DateTime? FinalizadaEmUtc, StatusVenda Status, decimal Total);
public sealed class ClienteException(int statusCode, string mensagem, string campo = "cliente") : Exception(mensagem)
{
    public int StatusCode { get; } = statusCode;
    public string Campo { get; } = campo;
}
