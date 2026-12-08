using Microsoft.AspNetCore.DataProtection;
using PDV.API.Servicos;
using PDV.Domain;
using Xunit;

namespace PDV.API.Tests;

public class AutorizacaoOfflinePdvServiceTests
{
    [Fact]
    public void ConcessaoProtegidaValidaSomenteParaOperacaoEOperadorEmitidos()
    {
        var servico = CriarServico();
        var emitida = Emitir(servico);

        Assert.True(servico.TentarValidar(emitida.ConcessaoProtegida,
            emitida.EmpresaId, emitida.FilialId, emitida.CaixaId,
            emitida.OperacaoId, emitida.OperadorId, out var concessao));
        Assert.Equal(emitida.Id, concessao!.Id);

        Assert.False(servico.TentarValidar(emitida.ConcessaoProtegida,
            emitida.EmpresaId, emitida.FilialId, emitida.CaixaId,
            Guid.NewGuid(), emitida.OperadorId, out _));
        Assert.False(servico.TentarValidar(emitida.ConcessaoProtegida + "alterado",
            emitida.EmpresaId, emitida.FilialId, emitida.CaixaId,
            emitida.OperacaoId, emitida.OperadorId, out _));
    }

    [Fact]
    public void ConcessaoExpiradaNaoPodeSerValidada()
    {
        var relogio = new RelogioFalso(DateTimeOffset.Parse("2026-12-08T12:00:00Z"));
        var servico = CriarServico(relogio);
        var emitida = Emitir(servico);
        relogio.Avançar(TimeSpan.FromHours(8));

        Assert.False(servico.TentarValidar(emitida.ConcessaoProtegida,
            emitida.EmpresaId, emitida.FilialId, emitida.CaixaId,
            emitida.OperacaoId, emitida.OperadorId, out _));
    }

    [Fact]
    public void ConcessaoExpiradaAindaAutorizaVendaOcorridaDuranteSuaValidade()
    {
        var relogio = new RelogioFalso(DateTimeOffset.Parse("2026-12-08T12:00:00Z"));
        var servico = CriarServico(relogio);
        var emitida = Emitir(servico);
        relogio.Avançar(TimeSpan.FromHours(8));

        Assert.True(servico.TentarValidarVenda(
            emitida.ConcessaoProtegida, emitida.EmpresaId, emitida.FilialId,
            emitida.CaixaId, emitida.OperacaoId, emitida.OperadorId,
            emitida.SnapshotId, emitida.EmitidaEmUtc.AddHours(1), out var concessao));
        Assert.Equal(emitida.Id, concessao!.Id);
        Assert.False(servico.TentarValidarVenda(
            emitida.ConcessaoProtegida, emitida.EmpresaId, emitida.FilialId,
            emitida.CaixaId, emitida.OperacaoId, emitida.OperadorId,
            emitida.SnapshotId, emitida.ExpiraEmUtc, out _));
    }

    [Fact]
    public void ConcessaoFicaVinculadaAoSnapshotERegrasDePagamento()
    {
        var servico = CriarServico();
        var emitida = servico.Emitir(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), true, true, false, true);

        Assert.True(servico.TentarValidar(
            emitida.ConcessaoProtegida, emitida.EmpresaId, emitida.FilialId,
            emitida.CaixaId, emitida.OperacaoId, emitida.OperadorId, out var concessao));
        Assert.Equal(emitida.SnapshotId, concessao!.SnapshotId);
        Assert.True(concessao.PermitePagamentoDividido);
        Assert.True(concessao.ExigeRecebidoDinheiro);
        Assert.False(concessao.ExigeRecebidoCredito);
        Assert.True(concessao.ExigeRecebidoDebito);
    }

    [Fact]
    public void ExcecaoGerencialOfflineProtegidaVinculaOperacaoOperadorEValor()
    {
        var servico = CriarServico();
        var baseAutorizacao = Emitir(servico);
        var gerenteId = Guid.NewGuid();
        var excecao = servico.EmitirExcecaoGerencial(
            Guid.NewGuid(), baseAutorizacao.Id, baseAutorizacao.EmpresaId,
            baseAutorizacao.FilialId, baseAutorizacao.CaixaId, baseAutorizacao.OperacaoId,
            baseAutorizacao.OperadorId, gerenteId, baseAutorizacao.SnapshotId,
            baseAutorizacao.ExpiraEmUtc);

        Assert.True(servico.TentarValidarExcecaoGerencial(
            excecao.ConcessaoProtegida, excecao.Id, baseAutorizacao.Id,
            baseAutorizacao.EmpresaId, baseAutorizacao.FilialId, baseAutorizacao.CaixaId,
            baseAutorizacao.OperacaoId, baseAutorizacao.OperadorId, baseAutorizacao.SnapshotId,
            excecao.EmitidaEmUtc, 500m, out var validada));
        Assert.Equal(gerenteId, validada!.AutorizadorId);
        Assert.False(servico.TentarValidarExcecaoGerencial(
            excecao.ConcessaoProtegida, excecao.Id, baseAutorizacao.Id,
            baseAutorizacao.EmpresaId, baseAutorizacao.FilialId, baseAutorizacao.CaixaId,
            baseAutorizacao.OperacaoId, baseAutorizacao.OperadorId, baseAutorizacao.SnapshotId,
            excecao.EmitidaEmUtc, 500.01m, out _));
        Assert.False(servico.TentarValidarExcecaoGerencial(
            excecao.ConcessaoProtegida, excecao.Id, baseAutorizacao.Id,
            baseAutorizacao.EmpresaId, baseAutorizacao.FilialId, Guid.NewGuid(),
            baseAutorizacao.OperacaoId, baseAutorizacao.OperadorId, baseAutorizacao.SnapshotId,
            excecao.EmitidaEmUtc, 10m, out _));
    }

    [Fact]
    public void ExcecaoGerencialValidaVendaOcorridaNaJanelaMesmoAposExpiracao()
    {
        var relogio = new RelogioFalso(DateTimeOffset.Parse("2026-12-08T12:00:00Z"));
        var servico = CriarServico(relogio);
        var baseAutorizacao = Emitir(servico);
        var excecao = servico.EmitirExcecaoGerencial(
            Guid.NewGuid(), baseAutorizacao.Id, baseAutorizacao.EmpresaId,
            baseAutorizacao.FilialId, baseAutorizacao.CaixaId, baseAutorizacao.OperacaoId,
            baseAutorizacao.OperadorId, Guid.NewGuid(), baseAutorizacao.SnapshotId,
            baseAutorizacao.ExpiraEmUtc);
        relogio.Avançar(TimeSpan.FromHours(8));

        Assert.True(servico.TentarValidarExcecaoGerencial(
            excecao.ConcessaoProtegida, excecao.Id, baseAutorizacao.Id,
            baseAutorizacao.EmpresaId, baseAutorizacao.FilialId, baseAutorizacao.CaixaId,
            baseAutorizacao.OperacaoId, baseAutorizacao.OperadorId, baseAutorizacao.SnapshotId,
            excecao.EmitidaEmUtc.AddHours(1), 10m, out _));
        Assert.False(servico.TentarValidarExcecaoGerencial(
            excecao.ConcessaoProtegida, excecao.Id, baseAutorizacao.Id,
            baseAutorizacao.EmpresaId, baseAutorizacao.FilialId, baseAutorizacao.CaixaId,
            baseAutorizacao.OperacaoId, baseAutorizacao.OperadorId, baseAutorizacao.SnapshotId,
            excecao.ExpiraEmUtc, 10m, out _));
    }

    private static AutorizacaoOfflinePdvDto Emitir(AutorizacaoOfflinePdvService servico)
        => servico.Emitir(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), false, false, false, false);

    private static AutorizacaoOfflinePdvService CriarServico(TimeProvider? relogio = null)
        => new(new EphemeralDataProtectionProvider(), relogio ?? TimeProvider.System);

    private sealed class RelogioFalso(DateTimeOffset agora) : TimeProvider
    {
        private DateTimeOffset _agora = agora;

        public override DateTimeOffset GetUtcNow() => _agora;

        public void Avançar(TimeSpan duracao) => _agora += duracao;
    }
}
