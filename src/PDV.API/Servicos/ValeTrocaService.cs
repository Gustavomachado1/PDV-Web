using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using PDV.Domain;
using PDV.Infrastructure;

namespace PDV.API.Servicos;

public sealed class ValeTrocaService(PdvDbContext db, IMemoryCache cache)
{
    public ValeTrocaService(PdvDbContext db) : this(db, new MemoryCache(new MemoryCacheOptions())) { }
    public async Task<ValeTroca> EmitirAsync(
        Guid empresaId, Guid filialId, Guid? clienteId, Guid devolucaoId,
        decimal valor, Guid usuarioId, DateTime emitidoEmUtc, CancellationToken ct)
    {
        var existente = await db.ValesTroca.SingleOrDefaultAsync(
            x => x.DevolucaoVendaId == devolucaoId && x.ValeOrigemId == null, ct);
        if (existente is not null) return existente;

        var politica = await db.PoliticasDevolucao.AsNoTracking().SingleOrDefaultAsync(ct);
        var validadeDias = politica?.ValidadeValeTrocaDias ?? 180;
        if (validadeDias is < 1 or > 3650)
            throw new InvalidOperationException("A validade configurada para vales-troca está fora do intervalo permitido.");

        var codigo = await GerarCodigoUnicoAsync(ct);
        var vale = new ValeTroca
        {
            EmpresaId = empresaId,
            FilialEmissaoId = filialId,
            DevolucaoVendaId = devolucaoId,
            ClienteId = clienteId,
            Codigo = codigo,
            Saldo = decimal.Round(valor, 2, MidpointRounding.AwayFromZero),
            EmitidoEmUtc = emitidoEmUtc,
            ValidoAteUtc = emitidoEmUtc.AddDays(validadeDias),
            Situacao = SituacaoValeTroca.Disponivel
        };
        db.ValesTroca.Add(vale);
        db.MovimentosValesTroca.Add(new MovimentoValeTroca
        {
            EmpresaId = empresaId,
            ValeTrocaId = vale.Id,
            DevolucaoVendaId = devolucaoId,
            UsuarioId = usuarioId,
            OperacaoId = devolucaoId,
            Tipo = TipoMovimentoValeTroca.Emissao,
            Valor = vale.Saldo,
            SaldoAnterior = 0m,
            SaldoResultante = vale.Saldo,
            OcorridoEmUtc = emitidoEmUtc
        });
        return vale;
    }

    public async Task<ValeTrocaConsultaDto> ConsultarAsync(
        string? codigo, Guid? clienteId, CancellationToken ct)
    {
        var normalizado = NormalizarCodigo(codigo);
        var cacheKey = $"vale_tentativas_{normalizado}";
        var tentativas = cache.Get<int>(cacheKey);
        if (tentativas >= 5)
            throw PdvException.Conflito("O vale-troca está temporariamente bloqueado devido a excesso de tentativas inválidas.");

        var vale = await db.ValesTroca.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Codigo == normalizado, ct);

        if (vale is null)
        {
            cache.Set(cacheKey, tentativas + 1, TimeSpan.FromMinutes(15));
            throw PdvException.NaoEncontrado("Vale-troca não encontrado.");
        }

        cache.Remove(cacheKey);
        ValidarDisponibilidade(vale, clienteId, DateTime.UtcNow);
        return new ValeTrocaConsultaDto(vale.Id, vale.Codigo, vale.Saldo,
            vale.EmitidoEmUtc, vale.ValidoAteUtc, vale.Situacao, vale.ClienteId);
    }

    public async Task<IReadOnlyList<ValeTrocaConsultaDto>> ListarPorClienteAsync(Guid clienteId, CancellationToken ct)
    {
        var agoraUtc = DateTime.UtcNow;
        var vales = await db.ValesTroca.AsNoTracking()
            .Where(x => x.ClienteId == clienteId &&
                        x.ValidoAteUtc > agoraUtc &&
                        (x.Situacao == SituacaoValeTroca.Disponivel || x.Situacao == SituacaoValeTroca.UtilizadoParcialmente) &&
                        x.Saldo > 0m)
            .OrderBy(x => x.ValidoAteUtc)
            .ToListAsync(ct);

        return vales.Select(v => new ValeTrocaConsultaDto(
            v.Id, v.Codigo, v.Saldo, v.EmitidoEmUtc, v.ValidoAteUtc, v.Situacao, v.ClienteId)).ToArray();
    }

    public async Task<ValeTrocaUsoDto> UtilizarAsync(
        string? codigo, decimal valor, Guid empresaId, Guid? clienteId,
        Guid vendaId, Guid usuarioId, DateTime ocorridoEmUtc, CancellationToken ct)
    {
        var normalizado = NormalizarCodigo(codigo);
        var vale = await db.ValesTroca
            .SingleOrDefaultAsync(x => x.Codigo == normalizado, ct)
            ?? throw PdvException.NaoEncontrado("Vale-troca não encontrado.");
        ValidarDisponibilidade(vale, clienteId, ocorridoEmUtc);
        if (vale.EmpresaId != empresaId)
            throw PdvException.NaoEncontrado("Vale-troca não encontrado.");
        if (decimal.Round(valor, 2, MidpointRounding.AwayFromZero) != valor)
            throw PdvException.Validacao("O valor do vale-troca deve ter no máximo duas casas decimais.", "valor");
        if (valor <= 0m || valor > vale.Saldo)
            throw PdvException.Conflito("O valor informado excede o saldo disponível do vale-troca.");

        var politica = await db.PoliticasDevolucao.AsNoTracking().SingleOrDefaultAsync(ct);
        if (valor < vale.Saldo && politica?.PermiteUsoParcialValeTroca == false)
            throw PdvException.Conflito("A política da empresa não permite uso parcial deste vale-troca.");

        var saldoAnterior = vale.Saldo;
        vale.Saldo = decimal.Round(vale.Saldo - valor, 2, MidpointRounding.AwayFromZero);
        db.MovimentosValesTroca.Add(new MovimentoValeTroca
        {
            EmpresaId = empresaId,
            ValeTrocaId = vale.Id,
            VendaId = vendaId,
            UsuarioId = usuarioId,
            OperacaoId = vendaId,
            Tipo = TipoMovimentoValeTroca.Utilizacao,
            Valor = valor,
            SaldoAnterior = saldoAnterior,
            SaldoResultante = vale.Saldo,
            OcorridoEmUtc = ocorridoEmUtc
        });

        if (vale.Saldo == 0m)
        {
            vale.Situacao = SituacaoValeTroca.Utilizado;
            return new ValeTrocaUsoDto(vale.Id, null);
        }

        var saldoTransferido = vale.Saldo;
        vale.Saldo = 0m;
        vale.Situacao = SituacaoValeTroca.UtilizadoParcialmente;
        db.MovimentosValesTroca.Add(new MovimentoValeTroca
        {
            EmpresaId = empresaId,
            ValeTrocaId = vale.Id,
            VendaId = vendaId,
            UsuarioId = usuarioId,
            OperacaoId = vendaId,
            Tipo = TipoMovimentoValeTroca.ReemissaoSaldo,
            Valor = saldoTransferido,
            SaldoAnterior = saldoTransferido,
            SaldoResultante = 0m,
            OcorridoEmUtc = ocorridoEmUtc
        });

        var codigoNovo = await GerarCodigoUnicoAsync(ct);
        var novoVale = new ValeTroca
        {
            EmpresaId = vale.EmpresaId,
            FilialEmissaoId = vale.FilialEmissaoId,
            DevolucaoVendaId = vale.DevolucaoVendaId,
            ClienteId = vale.ClienteId,
            ValeOrigemId = vale.Id,
            Codigo = codigoNovo,
            Saldo = saldoTransferido,
            EmitidoEmUtc = ocorridoEmUtc,
            ValidoAteUtc = vale.ValidoAteUtc,
            Situacao = SituacaoValeTroca.Disponivel
        };
        db.ValesTroca.Add(novoVale);
        db.MovimentosValesTroca.Add(new MovimentoValeTroca
        {
            EmpresaId = vale.EmpresaId,
            ValeTrocaId = novoVale.Id,
            VendaId = vendaId,
            UsuarioId = usuarioId,
            OperacaoId = vendaId,
            Tipo = TipoMovimentoValeTroca.Emissao,
            Valor = saldoTransferido,
            SaldoAnterior = 0m,
            SaldoResultante = saldoTransferido,
            OcorridoEmUtc = ocorridoEmUtc
        });
        return new ValeTrocaUsoDto(vale.Id, novoVale.Codigo);
    }

    public async Task RestaurarCancelamentoAsync(
        Guid valeTrocaId, decimal valor, Guid vendaId, Guid usuarioId,
        DateTime ocorridoEmUtc, CancellationToken ct)
    {
        await RestaurarAsync(valeTrocaId, valor, vendaId, vendaId, usuarioId,
            TipoMovimentoValeTroca.RestauracaoCancelamento, ocorridoEmUtc, ct);
    }

    public async Task RestaurarDevolucaoAsync(
        Guid valeTrocaId, decimal valor, Guid devolucaoId, Guid vendaId, Guid usuarioId,
        DateTime ocorridoEmUtc, CancellationToken ct)
    {
        await RestaurarAsync(valeTrocaId, valor, devolucaoId, vendaId, usuarioId,
            TipoMovimentoValeTroca.RestauracaoDevolucao, ocorridoEmUtc, ct);
    }

    private async Task RestaurarAsync(
        Guid valeTrocaId, decimal valor, Guid operacaoId, Guid? vendaId, Guid usuarioId,
        TipoMovimentoValeTroca tipo, DateTime ocorridoEmUtc, CancellationToken ct)
    {
        if (await db.MovimentosValesTroca.AnyAsync(x =>
                x.ValeTrocaId == valeTrocaId && x.OperacaoId == operacaoId &&
                x.Tipo == tipo, ct))
            return;
        var vale = await db.ValesTroca.SingleOrDefaultAsync(x => x.Id == valeTrocaId, ct)
            ?? throw PdvException.Conflito("O vale-troca utilizado não foi encontrado para restauração.");
        var saldoAnterior = vale.Saldo;
        vale.Saldo = decimal.Round(vale.Saldo + valor, 2, MidpointRounding.AwayFromZero);
        if (vale.Situacao != SituacaoValeTroca.Cancelado)
            vale.Situacao = vale.ValidoAteUtc > ocorridoEmUtc
                ? SituacaoValeTroca.Disponivel
                : SituacaoValeTroca.UtilizadoParcialmente;
        db.MovimentosValesTroca.Add(new MovimentoValeTroca
        {
            EmpresaId = vale.EmpresaId,
            ValeTrocaId = vale.Id,
            VendaId = vendaId,
            UsuarioId = usuarioId,
            OperacaoId = operacaoId,
            Tipo = tipo,
            Valor = valor,
            SaldoAnterior = saldoAnterior,
            SaldoResultante = vale.Saldo,
            OcorridoEmUtc = ocorridoEmUtc
        });
    }

    private async Task<string> GerarCodigoUnicoAsync(CancellationToken ct)
    {
        for (var tentativa = 0; tentativa < 5; tentativa++)
        {
            var codigo = $"{RandomNumberGenerator.GetInt32(0, 1_000_000_000):D9}" +
                         $"{RandomNumberGenerator.GetInt32(0, 10_000_000):D7}";
            if (!await db.ValesTroca.IgnoreQueryFilters().AnyAsync(x => x.Codigo == codigo, ct)) return codigo;
        }
        throw new InvalidOperationException("Não foi possível gerar um código único para o vale-troca.");
    }

    private static string NormalizarCodigo(string? codigo)
    {
        var valor = codigo?.Trim();
        if (valor is null || valor.Length != 16 || valor.Any(c => c is < '0' or > '9'))
            throw PdvException.Validacao("Informe um código numérico de vale-troca com 16 dígitos.", "codigo");
        return valor;
    }

    private static void ValidarDisponibilidade(ValeTroca vale, Guid? clienteId, DateTime agoraUtc)
    {
        if (vale.ValidoAteUtc <= agoraUtc)
            throw PdvException.Conflito("O vale-troca está vencido.");
        if (vale.Situacao is not (SituacaoValeTroca.Disponivel or SituacaoValeTroca.UtilizadoParcialmente) ||
            vale.Saldo <= 0m)
            throw PdvException.Conflito("O vale-troca não possui saldo disponível.");
        if (vale.ClienteId is Guid clienteVinculado && clienteVinculado != clienteId)
            throw PdvException.Conflito("O vale-troca está vinculado a outro cliente.");
    }
}

public sealed record ValeTrocaConsultaDto(
    Guid ValeTrocaId, string Codigo, decimal Saldo, DateTime EmitidoEmUtc,
    DateTime ValidoAteUtc, SituacaoValeTroca Situacao, Guid? ClienteId);

public sealed record ValeTrocaUsoDto(Guid ValeTrocaId, string? CodigoNovoVale);
