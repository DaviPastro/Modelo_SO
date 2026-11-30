namespace OsSimulator.Core;

// Bloco (disco) × caractere (terminal)
public enum TipoDispositivo { Bloco, Caractere }

// Pedido de E/S na fila do dispositivo
public sealed record RequisicaoEs(BlocoControleThread Thread, bool Bloqueante, int TempoSolicitacao);

// Resultado de E/S não bloqueante (vai para o TCB)
public sealed record ResultadoEs(string Dispositivo, int TempoSolicitacao, int TempoConclusao);

// Dispositivo: fila FCFS, um pedido por vez, tempo fixo
public sealed class Dispositivo
{
    // nomes válidos na carga
    public static readonly string[] NomesConhecidos = ["disco", "terminal"];

    private readonly Queue<RequisicaoEs> _fila = new();

    public Dispositivo(string nome, TipoDispositivo tipo, int tempoServico)
    {
        Nome = nome;
        Tipo = tipo;
        TempoServico = tempoServico;
    }

    public string Nome { get; }
    public TipoDispositivo Tipo { get; }
    public int TempoServico { get; }

    // em atendimento; null = livre
    public RequisicaoEs? EmAtendimento { get; private set; }
    public bool Ocupado => EmAtendimento is not null;
    public int TamanhoFila => _fila.Count;

    // Métricas
    public int TempoOcupado { get; private set; }
    public int RequisicoesAtendidas { get; private set; }

    // enfileira; true = estava livre e já começou
    internal bool Enfileirar(RequisicaoEs requisicao)
    {
        _fila.Enqueue(requisicao);
        return !Ocupado && IniciarProximo();
    }

    // próximo da fila; false = fila vazia
    internal bool IniciarProximo()
    {
        if (_fila.Count == 0) return false;
        EmAtendimento = _fila.Dequeue();
        return true;
    }

    // conclui o atual (chamado na interrupção)
    internal RequisicaoEs Concluir()
    {
        var concluida = EmAtendimento ?? throw new InvalidOperationException($"{Nome} não está atendendo nenhum pedido.");
        EmAtendimento = null;
        TempoOcupado += TempoServico;
        RequisicoesAtendidas++;
        return concluida;
    }
}
