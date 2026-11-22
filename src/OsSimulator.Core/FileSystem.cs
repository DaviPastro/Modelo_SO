namespace OsSimulator.Core;

public enum TipoNo { Arquivo, Diretorio }

public enum AcaoArquivo { Criar, CriarDiretorio, Abrir, Ler, Escrever, Fechar, Remover, Listar }

/// <summary>
/// Nó-i simplificado (Tanenbaum, seção 4.3.2): os atributos de um arquivo ou diretório
/// e onde estão os seus dados (o primeiro bloco da cadeia).
/// </summary>
public sealed class NoI
{
    internal NoI(int numero, string nome, TipoNo tipo, string permissoes, int agora, NoI? pai)
    {
        Numero = numero;
        Nome = nome;
        Tipo = tipo;
        Permissoes = permissoes;
        Pai = pai;
        CriadoEm = agora;
        ModificadoEm = agora;
        AcessadoEm = agora;
    }

    public int Numero { get; }
    public string Nome { get; }
    public TipoNo Tipo { get; }

    /// <summary>"r" (somente leitura) ou "rw" (leitura e escrita).</summary>
    public string Permissoes { get; }
    public bool PermiteEscrita => Permissoes == "rw";

    public int Tamanho { get; internal set; }
    public int CriadoEm { get; }
    public int ModificadoEm { get; internal set; }
    public int AcessadoEm { get; internal set; }

    /// <summary>Início da cadeia de blocos (alocação encadeada). Nulo = arquivo vazio.</summary>
    public int? PrimeiroBloco { get; internal set; }
    public int QuantidadeBlocos { get; internal set; }

    public NoI? Pai { get; }

    /// <summary>Entradas do diretório (nome → nó-i). Vazio para arquivos.</summary>
    public SortedDictionary<string, NoI> Filhos { get; } = new(StringComparer.Ordinal);
}

/// <summary>
/// Entrada da tabela GLOBAL de arquivos abertos: qual arquivo, em que modo e a posição atual de leitura/escrita.
/// O descritor de cada processo aponta para uma destas entradas.
/// </summary>
public sealed class ArquivoAberto
{
    internal ArquivoAberto(NoI no, string caminho, string modo)
    {
        No = no;
        Caminho = caminho;
        Modo = modo;
    }

    public NoI No { get; }
    public string Caminho { get; }
    public string Modo { get; }
    public int Posicao { get; internal set; }
}

/// <summary>Resposta de uma operação: deu certo? mensagem para o log; precisa acessar o disco?</summary>
public sealed record ResultadoArquivo(bool Sucesso, string Mensagem, bool UsaDisco = false);

/// <summary>
/// Sistema de arquivos em memória: árvore de diretórios a partir da raiz, nós-i,
/// alocação ENCADEADA de blocos (cada bloco guarda o número do próximo — Tanenbaum, seção 4.3.2)
/// e tabela global de arquivos abertos.
/// </summary>
public sealed class SistemaArquivos
{
    public const int TamanhoBloco = 4;
    public const int TotalBlocos = 64;

    // O "disco" do sistema de arquivos: para cada bloco, se está ocupado e qual é o próximo da cadeia.
    private readonly bool[] _blocoOcupado = new bool[TotalBlocos];
    private readonly int?[] _proximoBloco = new int?[TotalBlocos];

    private readonly List<ArquivoAberto> _tabelaGlobal = [];
    private int _proximoNumeroNo = 1;

    public SistemaArquivos()
    {
        Raiz = new NoI(0, "/", TipoNo.Diretorio, "rw", 0, null);
    }

    public NoI Raiz { get; }
    public IReadOnlyList<ArquivoAberto> TabelaGlobal => _tabelaGlobal;
    public int BlocosLivres => _blocoOcupado.Count(ocupado => !ocupado);

    // Métricas
    public int OperacoesComSucesso { get; private set; }
    public int OperacoesInvalidas { get; private set; }

    /// <summary>Ponto de entrada: executa uma operação da carga para o processo informado.</summary>
    public ResultadoArquivo Executar(BlocoControleProcesso processo, OperacaoArquivo operacao, int agora)
    {
        var resultado = operacao.Acao switch
        {
            AcaoArquivo.Criar => Criar(operacao.Caminho, TipoNo.Arquivo, operacao.Permissoes, agora),
            AcaoArquivo.CriarDiretorio => Criar(operacao.Caminho, TipoNo.Diretorio, "rw", agora),
            AcaoArquivo.Abrir => Abrir(processo, operacao.Caminho, operacao.Modo, agora),
            AcaoArquivo.Ler => Ler(processo, operacao.Caminho, operacao.Bytes, agora),
            AcaoArquivo.Escrever => Escrever(processo, operacao.Caminho, operacao.Bytes, agora),
            AcaoArquivo.Fechar => Fechar(processo, operacao.Caminho),
            AcaoArquivo.Remover => Remover(operacao.Caminho, agora),
            AcaoArquivo.Listar => Listar(operacao.Caminho, agora),
            _ => Erro($"ação desconhecida: {operacao.Acao}"),
        };

        if (resultado.Sucesso) OperacoesComSucesso++;
        else OperacoesInvalidas++;
        return resultado;
    }

    /// <summary>Fecha todos os descritores de um processo que terminou. Retorna quantos foram fechados.</summary>
    public int FecharTodos(BlocoControleProcesso processo)
    {
        var descritores = processo.TabelaDescritores.Keys.ToList();
        foreach (var descritor in descritores)
            FecharDescritor(processo, descritor);
        return descritores.Count;
    }

    /// <summary>Segue os "ponteiros" a partir do primeiro bloco e devolve a cadeia completa.</summary>
    public IReadOnlyList<int> CadeiaDeBlocos(NoI no)
    {
        var cadeia = new List<int>();
        var atual = no.PrimeiroBloco;
        while (atual is not null)
        {
            cadeia.Add(atual.Value);
            atual = _proximoBloco[atual.Value];
        }
        return cadeia;
    }

    // ---------------------------------------------------------------- operações

    private ResultadoArquivo Criar(string caminho, TipoNo tipo, string permissoes, int agora)
    {
        var partes = Partes(caminho);
        if (partes is null || partes.Length == 0)
            return Erro($"caminho inválido para criar: '{caminho}'");

        var caminhoPai = "/" + string.Join('/', partes[..^1]);
        var pai = Resolver(caminhoPai);
        if (pai is null || pai.Tipo != TipoNo.Diretorio)
            return Erro($"o diretório '{caminhoPai}' não existe");

        var nome = partes[^1];
        if (pai.Filhos.ContainsKey(nome))
            return Erro($"'{Normalizar(caminho)}' já existe");

        var no = new NoI(_proximoNumeroNo++, nome, tipo, permissoes, agora, pai);
        pai.Filhos[nome] = no;
        pai.ModificadoEm = agora;

        var descricao = tipo == TipoNo.Diretorio ? "diretório" : "arquivo";
        return Ok($"{descricao} '{Normalizar(caminho)}' criado (nó-i {no.Numero}, permissões {permissoes})");
    }

    private ResultadoArquivo Abrir(BlocoControleProcesso processo, string caminho, string modo, int agora)
    {
        var no = Resolver(caminho);
        if (no is null)
            return Erro($"'{caminho}' não existe");
        if (no.Tipo == TipoNo.Diretorio)
            return Erro($"'{caminho}' é um diretório e não pode ser aberto como arquivo");
        if (modo == "rw" && !no.PermiteEscrita)
            return Erro($"permissão negada: '{caminho}' é somente leitura (r)");

        var caminhoNormal = Normalizar(caminho);
        if (DescritorDe(processo, caminhoNormal) is not null)
            return Erro($"'{caminhoNormal}' já está aberto por {processo.Identificador}");

        // 1) nova entrada na tabela global; 2) menor descritor livre na tabela do processo aponta para ela.
        var aberto = new ArquivoAberto(no, caminhoNormal, modo);
        _tabelaGlobal.Add(aberto);

        var descritor = 0;
        while (processo.TabelaDescritores.ContainsKey(descritor)) descritor++;
        processo.TabelaDescritores[descritor] = aberto;
        no.AcessadoEm = agora;

        return Ok($"'{caminhoNormal}' aberto em modo {modo}: descritor {descritor} de {processo.Identificador} " +
                  $"(entradas na tabela global: {_tabelaGlobal.Count})");
    }

    private ResultadoArquivo Ler(BlocoControleProcesso processo, string caminho, int bytes, int agora)
    {
        var caminhoNormal = Normalizar(caminho);
        var descritor = DescritorDe(processo, caminhoNormal);
        if (descritor is null)
            return Erro($"leitura de '{caminhoNormal}', que não está aberto por {processo.Identificador}");

        var aberto = processo.TabelaDescritores[descritor.Value];
        var no = aberto.No;
        var lidos = Math.Min(bytes, no.Tamanho - aberto.Posicao);
        if (lidos <= 0)
            return Ok($"descritor {descritor}: fim do arquivo '{caminhoNormal}', 0 byte(s) lidos");

        var inicio = aberto.Posicao;
        aberto.Posicao += lidos;
        no.AcessadoEm = agora;

        return Ok($"descritor {descritor}: leu {lidos} byte(s) de '{caminhoNormal}' (posição {inicio} -> {aberto.Posicao}); " +
                  DescreverBlocos(no, inicio, lidos), usaDisco: true);
    }

    private ResultadoArquivo Escrever(BlocoControleProcesso processo, string caminho, int bytes, int agora)
    {
        var caminhoNormal = Normalizar(caminho);
        var descritor = DescritorDe(processo, caminhoNormal);
        if (descritor is null)
            return Erro($"escrita em '{caminhoNormal}', que não está aberto por {processo.Identificador}");

        var aberto = processo.TabelaDescritores[descritor.Value];
        if (aberto.Modo != "rw")
            return Erro($"descritor {descritor}: '{caminhoNormal}' foi aberto somente para leitura");

        var no = aberto.No;
        var novoTamanho = Math.Max(no.Tamanho, aberto.Posicao + bytes);
        var blocosNecessarios = (novoTamanho + TamanhoBloco - 1) / TamanhoBloco;   // divisão arredondando para cima
        var faltam = blocosNecessarios - no.QuantidadeBlocos;
        if (faltam > BlocosLivres)
            return Erro($"disco cheio: '{caminhoNormal}' precisaria de mais {faltam} bloco(s), mas há {BlocosLivres} livre(s)");

        for (var i = 0; i < faltam; i++)
            AnexarBloco(no);

        var inicio = aberto.Posicao;
        aberto.Posicao += bytes;
        no.Tamanho = novoTamanho;
        no.ModificadoEm = agora;
        no.AcessadoEm = agora;

        return Ok($"descritor {descritor}: escreveu {bytes} byte(s) em '{caminhoNormal}' (posição {inicio} -> {aberto.Posicao}, tamanho {no.Tamanho}); " +
                  DescreverBlocos(no, inicio, bytes), usaDisco: true);
    }

    private ResultadoArquivo Fechar(BlocoControleProcesso processo, string caminho)
    {
        var caminhoNormal = Normalizar(caminho);
        var descritor = DescritorDe(processo, caminhoNormal);
        if (descritor is null)
            return Erro($"fechamento de '{caminhoNormal}', que não está aberto por {processo.Identificador}");

        FecharDescritor(processo, descritor.Value);
        return Ok($"descritor {descritor} ('{caminhoNormal}') fechado (entradas na tabela global: {_tabelaGlobal.Count})");
    }

    private ResultadoArquivo Remover(string caminho, int agora)
    {
        var no = Resolver(caminho);
        if (no is null)
            return Erro($"'{caminho}' não existe");
        if (no == Raiz)
            return Erro("a raiz não pode ser removida");

        var caminhoNormal = Normalizar(caminho);
        if (no.Tipo == TipoNo.Diretorio && no.Filhos.Count > 0)
            return Erro($"o diretório '{caminhoNormal}' não está vazio");
        if (_tabelaGlobal.Any(aberto => aberto.No == no))
            return Erro($"'{caminhoNormal}' está aberto e não pode ser removido");

        // Devolve os blocos da cadeia e tira a entrada do diretório pai.
        var blocos = CadeiaDeBlocos(no);
        foreach (var bloco in blocos)
        {
            _blocoOcupado[bloco] = false;
            _proximoBloco[bloco] = null;
        }
        no.Pai!.Filhos.Remove(no.Nome);
        no.Pai.ModificadoEm = agora;

        return Ok($"'{caminhoNormal}' removido; {blocos.Count} bloco(s) liberado(s)");
    }

    private ResultadoArquivo Listar(string caminho, int agora)
    {
        var no = Resolver(caminho);
        if (no is null)
            return Erro($"'{caminho}' não existe");
        if (no.Tipo != TipoNo.Diretorio)
            return Erro($"'{caminho}' não é um diretório");

        no.AcessadoEm = agora;
        var itens = no.Filhos.Values.Select(filho => filho.Tipo == TipoNo.Diretorio
            ? $"{filho.Nome}/"
            : $"{filho.Nome} ({filho.Tamanho} B, {filho.QuantidadeBlocos} bloco(s), {filho.Permissoes})");
        var conteudo = no.Filhos.Count == 0 ? "(vazio)" : string.Join(" | ", itens);
        return Ok($"conteúdo de '{Normalizar(caminho)}': {conteudo}");
    }

    // ---------------------------------------------------------------- auxiliares

    /// <summary>Pega o primeiro bloco livre e o pendura no FIM da cadeia do arquivo.</summary>
    private void AnexarBloco(NoI no)
    {
        var novo = Array.IndexOf(_blocoOcupado, false);
        _blocoOcupado[novo] = true;
        _proximoBloco[novo] = null;

        if (no.PrimeiroBloco is null)
            no.PrimeiroBloco = novo;
        else
            _proximoBloco[CadeiaDeBlocos(no)[^1]] = novo;   // o antigo último bloco passa a apontar para o novo

        no.QuantidadeBlocos++;
    }

    /// <summary>Mostra quais blocos da cadeia uma leitura/escrita tocou e quantos ponteiros foi preciso seguir até eles.</summary>
    private string DescreverBlocos(NoI no, int inicio, int quantidade)
    {
        var cadeia = CadeiaDeBlocos(no);
        var primeiro = inicio / TamanhoBloco;
        var ultimo = (inicio + quantidade - 1) / TamanhoBloco;
        var usados = cadeia.Skip(primeiro).Take(ultimo - primeiro + 1);
        return $"blocos [{string.Join(", ", usados)}] (cadeia: {string.Join(" -> ", cadeia)}; " +
               $"{primeiro} ponteiro(s) seguido(s) até o primeiro bloco usado)";
    }

    private void FecharDescritor(BlocoControleProcesso processo, int descritor)
    {
        _tabelaGlobal.Remove(processo.TabelaDescritores[descritor]);
        processo.TabelaDescritores.Remove(descritor);
    }

    private static int? DescritorDe(BlocoControleProcesso processo, string caminhoNormal)
    {
        foreach (var (descritor, aberto) in processo.TabelaDescritores)
            if (aberto.Caminho == caminhoNormal) return descritor;
        return null;
    }

    /// <summary>Anda pela árvore a partir da raiz, um nome por vez. Nulo se algum trecho não existir.</summary>
    private NoI? Resolver(string caminho)
    {
        var partes = Partes(caminho);
        if (partes is null) return null;

        var atual = Raiz;
        foreach (var nome in partes)
        {
            if (atual.Tipo != TipoNo.Diretorio || !atual.Filhos.TryGetValue(nome, out var filho))
                return null;
            atual = filho;
        }
        return atual;
    }

    private static string[]? Partes(string caminho) =>
        caminho.StartsWith('/') ? caminho.Split('/', StringSplitOptions.RemoveEmptyEntries) : null;

    private static string Normalizar(string caminho) =>
        "/" + string.Join('/', caminho.Split('/', StringSplitOptions.RemoveEmptyEntries));

    private static ResultadoArquivo Ok(string mensagem, bool usaDisco = false) => new(true, mensagem, usaDisco);
    private static ResultadoArquivo Erro(string mensagem) => new(false, mensagem);
}
