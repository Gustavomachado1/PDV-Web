namespace PDV.API.Servicos;

public sealed class IaConsultivaService
{
    private readonly Dictionary<string, string> _documentos = [];
    private long _feedbacksPositivos;
    private long _feedbacksNegativos;

    public IaConsultivaService(IWebHostEnvironment? environment = null)
    {
        CarregarDocumentacao(environment?.ContentRootPath);
    }

    private void CarregarDocumentacao(string? contentRootPath)
    {
        var baseDir = contentRootPath ?? Directory.GetCurrentDirectory();
        var candidatos = new[]
        {
            Path.Combine(baseDir, "..", "..", "..", "..", "documentation", "documentation"),
            Path.Combine(baseDir, "..", "..", "..", "documentation", "documentation"),
            Path.Combine(baseDir, "..", "..", "documentation", "documentation"),
            Path.Combine(baseDir, "documentation", "documentation"),
            Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "documentation", "documentation")
        };

        string? docDir = null;
        foreach (var c in candidatos)
        {
            var path = Path.GetFullPath(c);
            if (Directory.Exists(path))
            {
                docDir = path;
                break;
            }
        }

        if (docDir is not null)
        {
            foreach (var arquivo in Directory.GetFiles(docDir, "*.md"))
            {
                var nome = Path.GetFileName(arquivo);
                var conteudo = File.ReadAllText(arquivo);
                _documentos[nome] = conteudo;
            }
        }

        if (_documentos.Count == 0)
        {
            _documentos["02-ESCOPO-MVP.md"] = "MVP do PDV Web: catálogo, vendas, estoque, promoções, relatórios e devoluções.";
        }
    }

    public Task<IaConsultivaRespostaDto> ConsultarAsync(string? pergunta, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(pergunta))
            return Task.FromResult(new IaConsultivaRespostaDto(
                "Por favor, digite uma dúvida ou pergunta relacionada ao funcionamento do PDV Web.", []));

        var termoBusca = pergunta.Trim().ToLowerInvariant();
        var palavras = termoBusca.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        var trechosRelevantes = new List<string>();
        foreach (var (nomeDoc, conteudo) in _documentos)
        {
            var linhas = conteudo.Split('\n');
            foreach (var linha in linhas)
            {
                if (palavras.Any(p => linha.ToLowerInvariant().Contains(p)))
                {
                    var limpa = linha.Trim();
                    if (limpa.Length > 3 && !limpa.StartsWith("#"))
                        trechosRelevantes.Add(limpa);
                }
            }
        }

        var orientacao = trechosRelevantes.Count > 0
            ? "Com base na documentação oficial do PDV Web, aqui estão orientações relevantes:\n\n• " + string.Join("\n• ", trechosRelevantes.Distinct().Take(6))
            : "Não encontrei referências específicas na documentação oficial para a sua pergunta. O PDV Web contempla módulos de catálogo, preços, frente de caixa, estoque, promoções, clientes, relatórios, devoluções, operação offline e assinaturas SaaS. Consulte a documentação oficial para mais detalhes.";

        return Task.FromResult(new IaConsultivaRespostaDto(orientacao, [.. _documentos.Keys]));
    }

    public Task RegistrarFeedbackAsync(bool positivo, CancellationToken ct)
    {
        if (positivo)
            Interlocked.Increment(ref _feedbacksPositivos);
        else
            Interlocked.Increment(ref _feedbacksNegativos);

        return Task.CompletedTask;
    }

    public IaConsultivaMetricasDto ObterMetricas() =>
        new(Volatile.Read(ref _feedbacksPositivos), Volatile.Read(ref _feedbacksNegativos));
}

public sealed record IaConsultivaRequest(string Pergunta);
public sealed record IaConsultivaRespostaDto(string Resposta, IReadOnlyList<string> FontesConsultadas);
public sealed record FeedbackIaRequest(bool Positivo);
public sealed record IaConsultivaMetricasDto(long Positivos, long Negativos);
