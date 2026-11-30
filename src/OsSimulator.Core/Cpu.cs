namespace OsSimulator.Core;

// Registradores simulados (contexto da thread)
public sealed class ContextoCpu
{
    // PC: índice da operação atual
    public int ContadorPrograma { get; internal set; }

    // restante do surto; 0 = surto não iniciado
    public int TempoRestante { get; internal set; }
}

// CPU única
public sealed class Cpu
{
    public BlocoControleThread? ThreadAtual { get; private set; }
    public ContextoCpu? Registradores { get; private set; }
    public bool EmTrocaDeContexto { get; private set; }
    public bool Livre => ThreadAtual is null;

    public int QuantidadeTrocasContexto { get; private set; }
    public int TempoTotalTrocasContexto { get; private set; }

    // tempo útil (métrica)
    public int TempoUtil { get; private set; }

    internal void RegistrarTempoUtil(int duracao) => TempoUtil += duracao;

    // início da troca: reserva a CPU e conta a troca
    internal void IniciarTrocaDeContexto(BlocoControleThread thread, int custo)
    {
        if (!Livre) throw new InvalidOperationException("A CPU já está ocupada.");
        ThreadAtual = thread;
        EmTrocaDeContexto = true;
        QuantidadeTrocasContexto++;
        TempoTotalTrocasContexto += custo;
    }

    // fim da troca: POP do contexto
    internal void ConcluirTrocaDeContexto()
    {
        Registradores = ThreadAtual!.PilhaLogica.Pop();
        EmTrocaDeContexto = false;
    }

    // PUSH do contexto e libera a CPU (preempção/bloqueio)
    internal void SalvarContextoELiberar()
    {
        ThreadAtual!.PilhaLogica.Push(Registradores!);
        Liberar();
    }

    // libera sem salvar (thread terminou)
    internal void Liberar()
    {
        ThreadAtual = null;
        Registradores = null;
    }
}
