namespace OsSimulator.Core;

public abstract record Operacao { }

public sealed record OperacaoCpu(int Duracao) : Operacao;

public sealed record OperacaoEs(string Dispositivo, bool Bloqueante) : Operacao;

public sealed record OperacaoMemoria(int Endereco) : Operacao;

public sealed record OperacaoArquivo(AcaoArquivo Acao, string Caminho, int Bytes = 0, string Modo = "r", string Permissoes = "rw") : Operacao;
