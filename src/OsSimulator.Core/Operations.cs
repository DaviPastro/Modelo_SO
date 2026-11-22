namespace OsSimulator.Core;

/// <summary>
/// Uma instrução do "programa" de uma thread. Cada thread executa uma lista de operações em ordem.
/// Nas próximas etapas surgirão novos tipos: E/S (etapa 4), memória (etapa 5) e arquivo (etapa 6).
/// </summary>
public abstract record Operacao { }

/// <summary>Surto de CPU: a thread usa a CPU por <paramref name="Duracao"/> unidades de tempo lógico.</summary>
public sealed record OperacaoCpu(int Duracao) : Operacao;

/// <summary>
/// Pedido de E/S a um dispositivo ("disco" ou "terminal").
/// Bloqueante: a thread espera o dispositivo terminar. Não bloqueante: a thread segue executando
/// e o resultado é guardado no TCB quando o dispositivo terminar.
/// </summary>
public sealed record OperacaoEs(string Dispositivo, bool Bloqueante) : Operacao;

/// <summary>
/// Acesso a um endereço LÓGICO do espaço de endereçamento do processo.
/// Se a página estiver na memória (acerto), o acesso é imediato; se não (falta), a thread bloqueia.
/// </summary>
public sealed record OperacaoMemoria(int Endereco) : Operacao;

/// <summary>
/// Operação no sistema de arquivos. Ler e escrever (com sucesso) também geram um pedido BLOQUEANTE ao disco.
/// Modo de abertura: "r" (padrão) ou "rw". Permissões do arquivo criado: "rw" (padrão) ou "r".
/// </summary>
public sealed record OperacaoArquivo(AcaoArquivo Acao, string Caminho, int Bytes = 0, string Modo = "r", string Permissoes = "rw") : Operacao;
