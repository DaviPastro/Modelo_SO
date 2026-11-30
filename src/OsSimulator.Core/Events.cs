namespace OsSimulator.Core;

public enum TipoEvento { ChegadaProcesso, FimTrocaContexto, FimSurtoCpu, FimQuantum, InterrupcaoEs, FimFaltaPagina }

// Evento: o que acontece e quando (tempo lógico)
public sealed record EventoSimulacao(
    int Tempo,
    TipoEvento Tipo,
    BlocoControleProcesso Processo,
    BlocoControleThread? Thread = null,
    Dispositivo? Dispositivo = null,
    int? Pagina = null);

// Fila de eventos: chave (tempo, sequência) = determinismo
public sealed class FilaEventos
{
    private long _sequencia;
    private readonly PriorityQueue<EventoSimulacao, (int Tempo, long Sequencia)> _eventos = new();

    public int Quantidade => _eventos.Count;

    // sequência desempata eventos no mesmo instante
    public void Enfileirar(EventoSimulacao evento) => _eventos.Enqueue(evento, (evento.Tempo, _sequencia++));

    // retira o menor (tempo, sequência)
    public EventoSimulacao Retirar() => _eventos.Dequeue();
}

// Linha do log: [tempo] tipo sujeito descrição
public sealed record EntradaLog(int Tempo, string Tipo, string Sujeito, string Descricao)
{
    public override string ToString() => $"[{Tempo:D4}] {Tipo,-16} {Sujeito,-6} {Descricao}";
}
