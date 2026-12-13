using PDV.API.Servicos;
using Xunit;

namespace PDV.API.Tests;

public class IaConsultivaServiceTests
{
    [Fact]
    public async Task ConsultarComPerguntaVaziaRetornaOrientacaoPadrao()
    {
        var servico = new IaConsultivaService();
        var resultado = await servico.ConsultarAsync("", CancellationToken.None);

        Assert.NotNull(resultado.Resposta);
        Assert.NotEmpty(resultado.Resposta);
    }

    [Fact]
    public async Task ConsultarSobreAssuntoConhecidoRetornaFontesEorientacao()
    {
        var servico = new IaConsultivaService();
        var resultado = await servico.ConsultarAsync("devolução", CancellationToken.None);

        Assert.NotNull(resultado.Resposta);
        Assert.NotEmpty(resultado.FontesConsultadas);
    }

    [Fact]
    public async Task RegistrarFeedbackIncrementaMetricasAgregadas()
    {
        var servico = new IaConsultivaService();
        var metricasAntes = servico.ObterMetricas();

        await servico.RegistrarFeedbackAsync(positivo: true, CancellationToken.None);
        await servico.RegistrarFeedbackAsync(positivo: false, CancellationToken.None);

        var metricasDepois = servico.ObterMetricas();
        Assert.Equal(metricasAntes.Positivos + 1, metricasDepois.Positivos);
        Assert.Equal(metricasAntes.Negativos + 1, metricasDepois.Negativos);
    }
}
