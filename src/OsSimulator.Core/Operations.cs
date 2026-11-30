namespace OsSimulator.Core;

// Operação: uma instrução do programa da thread
public abstract record Operacao { }

// CPU por Duracao unidades
public sealed record OperacaoCpu(int Duracao) : Operacao;

// E/S: bloqueante espera; não bloqueante segue
public sealed record OperacaoEs(string Dispositivo, bool Bloqueante) : Operacao;

// memória: acerto segue, falta bloqueia
public sealed record OperacaoMemoria(int Endereco) : Operacao;

// arquivo: ler/escrever geram pedido bloqueante ao disco
public sealed record OperacaoArquivo(AcaoArquivo Acao, string Caminho, int Bytes = 0, string Modo = "r", string Permissoes = "rw") : Operacao;
