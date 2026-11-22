using System.Text.Json;

namespace OsSimulator.Core;

/// <summary>Lê o arquivo JSON da carga de trabalho, valida e monta os PCBs e TCBs.</summary>
public static class LeitorCargaTrabalho
{
    private static readonly JsonSerializerOptions OpcoesJson = new() { PropertyNameCaseInsensitive = true };

    public static CargaTrabalho Ler(string caminho)
    {
        if (!File.Exists(caminho))
            throw new ArgumentException($"Carga não encontrada: {caminho}");

        EntradaCarga? entrada;
        try
        {
            entrada = JsonSerializer.Deserialize<EntradaCarga>(File.ReadAllText(caminho), OpcoesJson);
        }
        catch (JsonException erro)
        {
            throw new ArgumentException($"JSON inválido: {erro.Message}");
        }

        if (entrada?.Processos is null || entrada.Processos.Count == 0)
            throw new ArgumentException("A carga deve conter ao menos um processo.");

        var idsProcessos = new HashSet<string>(StringComparer.Ordinal);
        var idsThreads = new HashSet<string>(StringComparer.Ordinal);
        var processos = new List<BlocoControleProcesso>();

        foreach (var origem in entrada.Processos)
        {
            if (string.IsNullOrWhiteSpace(origem.Identificador) || !idsProcessos.Add(origem.Identificador))
                throw new ArgumentException("Identificador de processo ausente ou duplicado.");
            if (origem.TempoChegada < 0)
                throw new ArgumentException($"Tempo de chegada inválido em {origem.Identificador}.");
            if (origem.Threads is null || origem.Threads.Count == 0)
                throw new ArgumentException($"{origem.Identificador} deve conter ao menos uma thread.");

            var processo = new BlocoControleProcesso(origem.Identificador, origem.TempoChegada, origem.Prioridade);
            foreach (var origemThread in origem.Threads)
                processo.Threads.Add(CriarThread(origemThread, processo, idsThreads));
            processos.Add(processo);
        }

        return new CargaTrabalho(processos);
    }

    private static BlocoControleThread CriarThread(EntradaThread origem, BlocoControleProcesso processo, HashSet<string> idsThreads)
    {
        if (string.IsNullOrWhiteSpace(origem.Identificador) || !idsThreads.Add(origem.Identificador))
            throw new ArgumentException($"Identificador de thread ausente ou duplicado em {processo.Identificador}.");
        if (origem.Operacoes is null || origem.Operacoes.Count == 0)
            throw new ArgumentException($"{origem.Identificador} deve conter ao menos uma operação.");

        var operacoes = origem.Operacoes.Select(op => CriarOperacao(op, origem.Identificador)).ToList();
        return new BlocoControleThread(origem.Identificador, processo, operacoes);
    }

    /// <summary>Converte uma operação do JSON no objeto correspondente. Novos tipos entram aqui.</summary>
    private static Operacao CriarOperacao(EntradaOperacao entrada, string idThread)
    {
        switch (entrada.Tipo?.ToLowerInvariant())
        {
            case "cpu":
                if (entrada.Duracao <= 0)
                    throw new ArgumentException($"Operação de CPU com duração inválida em {idThread}.");
                return new OperacaoCpu(entrada.Duracao);

            case "es":
                var dispositivo = entrada.Dispositivo?.ToLowerInvariant();
                if (dispositivo is null || !Dispositivo.NomesConhecidos.Contains(dispositivo))
                    throw new ArgumentException(
                        $"Dispositivo inválido '{entrada.Dispositivo}' em {idThread}. Use: {string.Join(", ", Dispositivo.NomesConhecidos)}.");
                return new OperacaoEs(dispositivo, entrada.Bloqueante ?? true);

            case "memoria":
                if (entrada.Endereco is null || entrada.Endereco < 0)
                    throw new ArgumentException($"Operação de memória sem endereço válido (>= 0) em {idThread}.");
                return new OperacaoMemoria(entrada.Endereco.Value);

            case "arquivo":
                return CriarOperacaoArquivo(entrada, idThread);

            default:
                throw new ArgumentException($"Tipo de operação desconhecido '{entrada.Tipo}' em {idThread}.");
        }
    }

    private static OperacaoArquivo CriarOperacaoArquivo(EntradaOperacao entrada, string idThread)
    {
        var acao = entrada.Acao?.ToLowerInvariant() switch
        {
            "criar" => AcaoArquivo.Criar,
            "criar_diretorio" => AcaoArquivo.CriarDiretorio,
            "abrir" => AcaoArquivo.Abrir,
            "ler" => AcaoArquivo.Ler,
            "escrever" => AcaoArquivo.Escrever,
            "fechar" => AcaoArquivo.Fechar,
            "remover" => AcaoArquivo.Remover,
            "listar" => AcaoArquivo.Listar,
            _ => throw new ArgumentException(
                $"Ação de arquivo inválida '{entrada.Acao}' em {idThread}. " +
                "Use: criar, criar_diretorio, abrir, ler, escrever, fechar, remover, listar."),
        };

        if (string.IsNullOrWhiteSpace(entrada.Caminho) || !entrada.Caminho.StartsWith('/'))
            throw new ArgumentException($"Operação de arquivo em {idThread} precisa de um caminho absoluto (começando com '/').");

        var bytes = entrada.Bytes ?? 0;
        if ((acao == AcaoArquivo.Ler || acao == AcaoArquivo.Escrever) && bytes <= 0)
            throw new ArgumentException($"Leitura/escrita em {idThread} precisa de \"bytes\" maior que zero.");

        var modo = entrada.Modo?.ToLowerInvariant() ?? "r";
        var permissoes = entrada.Permissoes?.ToLowerInvariant() ?? "rw";
        if (modo != "r" && modo != "rw")
            throw new ArgumentException($"Modo de abertura inválido '{entrada.Modo}' em {idThread}. Use r ou rw.");
        if (permissoes != "r" && permissoes != "rw")
            throw new ArgumentException($"Permissões inválidas '{entrada.Permissoes}' em {idThread}. Use r ou rw.");

        return new OperacaoArquivo(acao, entrada.Caminho, bytes, modo, permissoes);
    }

    // Classes que espelham o formato do JSON (usadas só durante a leitura).
    private sealed class EntradaCarga
    {
        public List<EntradaProcesso>? Processos { get; set; }
    }

    private sealed class EntradaProcesso
    {
        public string Identificador { get; set; } = "";
        public int TempoChegada { get; set; }
        public int Prioridade { get; set; }
        public List<EntradaThread>? Threads { get; set; }
    }

    private sealed class EntradaThread
    {
        public string Identificador { get; set; } = "";
        public List<EntradaOperacao>? Operacoes { get; set; }
    }

    private sealed class EntradaOperacao
    {
        public string? Tipo { get; set; }
        public int Duracao { get; set; }
        public string? Dispositivo { get; set; }
        public bool? Bloqueante { get; set; }   // se omitido, a E/S é bloqueante
        public int? Endereco { get; set; }      // endereço lógico (operação de memória)
        public string? Acao { get; set; }       // operação de arquivo: criar, abrir, ler...
        public string? Caminho { get; set; }
        public int? Bytes { get; set; }
        public string? Modo { get; set; }       // abertura: r ou rw
        public string? Permissoes { get; set; } // criação: r ou rw
    }
}
