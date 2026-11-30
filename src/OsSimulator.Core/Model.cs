namespace OsSimulator.Core;

public enum EstadoProcesso { Novo, Pronto, Executando, Bloqueado, Finalizado }
public enum EstadoThread { Novo, Pronto, Executando, Bloqueado, Finalizado }

public sealed class BlocoControleProcesso
{
    public BlocoControleProcesso(string identificador, int tempoChegada, int prioridade)
    {
        Identificador = identificador;
        TempoChegada = tempoChegada;
        Prioridade = prioridade;
    }

    public string Identificador { get; }
    public int TempoChegada { get; }
    public int Prioridade { get; }

    public int? TempoCriacao { get; internal set; }

    public EstadoProcesso Estado { get; private set; } = EstadoProcesso.Novo;

    public int ContadorProgramaLogico { get; internal set; }

    public int? TempoFinalizacao { get; internal set; }

    public EspacoEnderecamento EspacoEnderecamento { get; } = new();

    public int FaltasPagina { get; internal set; }

    public SortedDictionary<int, ArquivoAberto> TabelaDescritores { get; } = new();

    public List<BlocoControleThread> Threads { get; } = [];

    internal bool AtualizarEstado()
    {
        var anterior = Estado;

        if (Threads.All(t => t.Estado == EstadoThread.Finalizado)) Estado = EstadoProcesso.Finalizado;
        else if (Threads.Any(t => t.Estado == EstadoThread.Executando)) Estado = EstadoProcesso.Executando;
        else if (Threads.Any(t => t.Estado == EstadoThread.Pronto)) Estado = EstadoProcesso.Pronto;
        else if (Threads.Any(t => t.Estado == EstadoThread.Bloqueado)) Estado = EstadoProcesso.Bloqueado;
        else Estado = EstadoProcesso.Novo;

        return Estado != anterior;
    }
}

public sealed class BlocoControleThread
{
    public BlocoControleThread(string identificador, BlocoControleProcesso processo, IReadOnlyList<Operacao> operacoes)
    {
        Identificador = identificador;
        Processo = processo;
        Operacoes = operacoes;
        PilhaLogica.Push(new ContextoCpu());
    }

    public string Identificador { get; }
    public BlocoControleProcesso Processo { get; }
    public IReadOnlyList<Operacao> Operacoes { get; }
    public EstadoThread Estado { get; internal set; } = EstadoThread.Novo;

    public Stack<ContextoCpu> PilhaLogica { get; } = new();

    public int TempoChegada => Processo.TempoChegada;

    public int? TempoPrimeiroDespacho { get; internal set; }

    public int? TempoFinalizacao { get; internal set; }

    public int TempoEspera { get; internal set; }

    public int TempoCpu { get; internal set; }

    internal int? InicioEsperaAtual { get; set; }

    public int TempoBloqueado { get; internal set; }

    internal int? InicioBloqueioAtual { get; set; }

    public List<ResultadoEs> ResultadosEs { get; } = [];
}

public sealed record CargaTrabalho(IReadOnlyList<BlocoControleProcesso> Processos);
