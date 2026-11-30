namespace OsSimulator.Core;

// Estados (Tanenbaum 2.1.5)
public enum EstadoProcesso { Novo, Pronto, Executando, Bloqueado, Finalizado }
public enum EstadoThread { Novo, Pronto, Executando, Bloqueado, Finalizado }

// PCB: recursos do processo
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

    // instante de admissão
    public int? TempoCriacao { get; internal set; }

    public EstadoProcesso Estado { get; private set; } = EstadoProcesso.Novo;

    // total de operações concluídas
    public int ContadorProgramaLogico { get; internal set; }

    // fim da última thread
    public int? TempoFinalizacao { get; internal set; }

    // tabela de páginas (compartilhada pelas threads)
    public EspacoEnderecamento EspacoEnderecamento { get; } = new();

    // faltas de página do processo
    public int FaltasPagina { get; internal set; }

    // descritores -> tabela global
    public SortedDictionary<int, ArquivoAberto> TabelaDescritores { get; } = new();

    public List<BlocoControleThread> Threads { get; } = [];

    // estado derivado das threads; true = mudou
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

// TCB: execução da thread (unidade escalonada)
public sealed class BlocoControleThread
{
    public BlocoControleThread(string identificador, BlocoControleProcesso processo, IReadOnlyList<Operacao> operacoes)
    {
        Identificador = identificador;
        Processo = processo;
        Operacoes = operacoes;
        PilhaLogica.Push(new ContextoCpu());   // contexto inicial (PC = 0)
    }

    public string Identificador { get; }
    public BlocoControleProcesso Processo { get; }
    public IReadOnlyList<Operacao> Operacoes { get; }
    public EstadoThread Estado { get; internal set; } = EstadoThread.Novo;

    // pilha lógica: PUSH ao sair, POP ao voltar
    public Stack<ContextoCpu> PilhaLogica { get; } = new();

    // ---- Contabilidade (métricas)

    public int TempoChegada => Processo.TempoChegada;

    // 1º despacho (tempo de resposta)
    public int? TempoPrimeiroDespacho { get; internal set; }

    public int? TempoFinalizacao { get; internal set; }

    // total na fila de prontos
    public int TempoEspera { get; internal set; }

    // CPU útil consumida
    public int TempoCpu { get; internal set; }

    // início da espera atual; null = fora da fila
    internal int? InicioEsperaAtual { get; set; }

    // total bloqueada
    public int TempoBloqueado { get; internal set; }

    // início do bloqueio atual; null = não bloqueada
    internal int? InicioBloqueioAtual { get; set; }

    // resultados de E/S não bloqueante
    public List<ResultadoEs> ResultadosEs { get; } = [];
}

public sealed record CargaTrabalho(IReadOnlyList<BlocoControleProcesso> Processos);
