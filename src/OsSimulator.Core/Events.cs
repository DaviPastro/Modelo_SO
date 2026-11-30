namespace OsSimulator.Core;

public enum TipoEvento { ChegadaProcesso, FimTrocaContexto, FimSurtoCpu, FimQuantum, InterrupcaoEs, FimFaltaPagina }

public sealed record EventoSimulacao(
    int Tempo,
    TipoEvento Tipo,
    BlocoControleProcesso Processo,
    BlocoControleThread? Thread = null,
    Dispositivo? Dispositivo = null,
    int? Pagina = null);

public sealed class FilaEventos
{
    private long _sequencia;
    private readonly PriorityQueue<EventoSimulacao, (int Tempo, long Sequencia)> _eventos = new();

    public int Quantidade => _eventos.Count;

    public void Enfileirar(EventoSimulacao evento) => _eventos.Enqueue(evento, (evento.Tempo, _sequencia++));

    public EventoSimulacao Retirar() => _eventos.Dequeue();
}

public sealed record EntradaLog(int Tempo, string Tipo, string Sujeito, string Descricao)
{
    public override string ToString() => $"[{Tempo:D4}] {Tipo,-16} {Sujeito,-6} {Descricao}";
}
