namespace OsSimulator.Core;

public enum TipoDispositivo { Bloco, Caractere }

public sealed record RequisicaoEs(BlocoControleThread Thread, bool Bloqueante, int TempoSolicitacao);

public sealed record ResultadoEs(string Dispositivo, int TempoSolicitacao, int TempoConclusao);

public sealed class Dispositivo
{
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

    public RequisicaoEs? EmAtendimento { get; private set; }
    public bool Ocupado => EmAtendimento is not null;
    public int TamanhoFila => _fila.Count;

    public int TempoOcupado { get; private set; }
    public int RequisicoesAtendidas { get; private set; }

    internal bool Enfileirar(RequisicaoEs requisicao)
    {
        _fila.Enqueue(requisicao);
        return !Ocupado && IniciarProximo();
    }

    internal bool IniciarProximo()
    {
        if (_fila.Count == 0) return false;
        EmAtendimento = _fila.Dequeue();
        return true;
    }

    internal RequisicaoEs Concluir()
    {
        var concluida = EmAtendimento ?? throw new InvalidOperationException($"{Nome} não está atendendo nenhum pedido.");
        EmAtendimento = null;
        TempoOcupado += TempoServico;
        RequisicoesAtendidas++;
        return concluida;
    }
}
