namespace OsSimulator.Core;

public sealed class ContextoCpu
{
    public int ContadorPrograma { get; internal set; }

    public int TempoRestante { get; internal set; }
}

public sealed class Cpu
{
    public BlocoControleThread? ThreadAtual { get; private set; }
    public ContextoCpu? Registradores { get; private set; }
    public bool EmTrocaDeContexto { get; private set; }
    public bool Livre => ThreadAtual is null;

    public int QuantidadeTrocasContexto { get; private set; }
    public int TempoTotalTrocasContexto { get; private set; }

    public int TempoUtil { get; private set; }

    internal void RegistrarTempoUtil(int duracao) => TempoUtil += duracao;

    internal void IniciarTrocaDeContexto(BlocoControleThread thread, int custo)
    {
        if (!Livre) throw new InvalidOperationException("A CPU já está ocupada.");
        ThreadAtual = thread;
        EmTrocaDeContexto = true;
        QuantidadeTrocasContexto++;
        TempoTotalTrocasContexto += custo;
    }

    internal void ConcluirTrocaDeContexto()
    {
        Registradores = ThreadAtual!.PilhaLogica.Pop();
        EmTrocaDeContexto = false;
    }

    internal void SalvarContextoELiberar()
    {
        ThreadAtual!.PilhaLogica.Push(Registradores!);
        Liberar();
    }

    internal void Liberar()
    {
        ThreadAtual = null;
        Registradores = null;
    }
}
