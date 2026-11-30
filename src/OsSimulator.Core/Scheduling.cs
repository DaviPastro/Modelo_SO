namespace OsSimulator.Core;

public interface IEscalonador
{
    void Enfileirar(BlocoControleThread thread);
    BlocoControleThread? SelecionarProxima();
    bool PossuiThreadsProntas { get; }

    int? Quantum { get; }
}

public sealed class EscalonadorFcfs : IEscalonador
{
    private readonly Queue<BlocoControleThread> _filaProntos = new();

    public bool PossuiThreadsProntas => _filaProntos.Count > 0;
    public int? Quantum => null;

    public void Enfileirar(BlocoControleThread thread) => _filaProntos.Enqueue(thread);

    public BlocoControleThread? SelecionarProxima() => _filaProntos.Count == 0 ? null : _filaProntos.Dequeue();
}

public sealed class EscalonadorRoundRobin : IEscalonador
{
    private readonly Queue<BlocoControleThread> _filaProntos = new();

    public EscalonadorRoundRobin(int quantum)
    {
        if (quantum <= 0) throw new ArgumentException("O quantum deve ser maior que zero.");
        Quantum = quantum;
    }

    public bool PossuiThreadsProntas => _filaProntos.Count > 0;
    public int? Quantum { get; }

    public void Enfileirar(BlocoControleThread thread) => _filaProntos.Enqueue(thread);

    public BlocoControleThread? SelecionarProxima() => _filaProntos.Count == 0 ? null : _filaProntos.Dequeue();
}

public sealed class EscalonadorPrioridade : IEscalonador
{
    private long _sequencia;
    private readonly PriorityQueue<BlocoControleThread, (int Prioridade, long Sequencia)> _filaProntos = new();

    public bool PossuiThreadsProntas => _filaProntos.Count > 0;
    public int? Quantum => null;

    public void Enfileirar(BlocoControleThread thread) =>
        _filaProntos.Enqueue(thread, (thread.Processo.Prioridade, _sequencia++));

    public BlocoControleThread? SelecionarProxima() => _filaProntos.Count == 0 ? null : _filaProntos.Dequeue();
}

public static class FabricaEscalonador
{
    public static IEscalonador Criar(ConfiguracaoSimulacao configuracao) => configuracao.Algoritmo switch
    {
        "fcfs" => new EscalonadorFcfs(),
        "rr" => new EscalonadorRoundRobin(configuracao.Quantum),
        "prioridade" => new EscalonadorPrioridade(),
        _ => throw new ArgumentException($"Algoritmo desconhecido: '{configuracao.Algoritmo}'."),
    };
}
