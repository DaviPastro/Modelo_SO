namespace OsSimulator.Core;

/// <summary>Uma linha da tabela de páginas: a página está na memória? Em qual moldura? (Tanenbaum, seção 3.3.2)</summary>
public sealed class EntradaTabelaPaginas
{
    public bool Presente { get; internal set; }
    public int? Moldura { get; internal set; }
}

/// <summary>
/// Espaço de endereçamento de um processo, representado pela sua tabela de páginas.
/// As entradas são criadas na primeira vez que a página é referenciada (todas começam ausentes).
/// </summary>
public sealed class EspacoEnderecamento
{
    private readonly SortedDictionary<int, EntradaTabelaPaginas> _tabela = new();

    public IReadOnlyDictionary<int, EntradaTabelaPaginas> TabelaPaginas => _tabela;

    internal EntradaTabelaPaginas Entrada(int pagina)
    {
        if (!_tabela.TryGetValue(pagina, out var entrada))
        {
            entrada = new EntradaTabelaPaginas();
            _tabela[pagina] = entrada;
        }
        return entrada;
    }
}

/// <summary>Quem está ocupando uma moldura da memória física.</summary>
public sealed record OcupacaoMoldura(BlocoControleProcesso Processo, int Pagina);

/// <summary>Resultado da tradução de um endereço lógico. Moldura nula = falta de página.</summary>
public sealed record Traducao(int EnderecoLogico, int Pagina, int Deslocamento, int? Moldura, int? EnderecoFisico)
{
    public bool Acerto => Moldura is not null;
}

/// <summary>
/// Memória física dividida em molduras de tamanho fixo + política de substituição FIFO
/// (Tanenbaum, seção 3.4.3): quando não há moldura livre, sai a página carregada há mais tempo.
/// </summary>
public sealed class GerenciadorMemoria
{
    private readonly OcupacaoMoldura?[] _molduras;

    /// <summary>Ordem de carga das molduras ocupadas. Posição 0 = carregada há mais tempo (próxima vítima).</summary>
    private readonly List<int> _ordemCarga = [];

    public GerenciadorMemoria(int tamanhoPagina, int numeroMolduras)
    {
        TamanhoPagina = tamanhoPagina;
        _molduras = new OcupacaoMoldura?[numeroMolduras];
    }

    public int TamanhoPagina { get; }
    public int NumeroMolduras => _molduras.Length;
    public IReadOnlyList<OcupacaoMoldura?> Molduras => _molduras;

    // Métricas
    public int AcessosConcluidos { get; private set; }
    public int Faltas { get; private set; }
    public int Substituicoes { get; private set; }

    /// <summary>
    /// Endereço lógico → (página, deslocamento) → consulta a tabela de páginas.
    /// Se presente: endereço físico = moldura × tamanho da página + deslocamento.
    /// </summary>
    public Traducao Traduzir(BlocoControleProcesso processo, int enderecoLogico)
    {
        var pagina = enderecoLogico / TamanhoPagina;
        var deslocamento = enderecoLogico % TamanhoPagina;
        var entrada = processo.EspacoEnderecamento.Entrada(pagina);

        if (!entrada.Presente)
        {
            Faltas++;
            return new Traducao(enderecoLogico, pagina, deslocamento, null, null);
        }

        AcessosConcluidos++;
        var moldura = entrada.Moldura!.Value;
        return new Traducao(enderecoLogico, pagina, deslocamento, moldura, moldura * TamanhoPagina + deslocamento);
    }

    /// <summary>
    /// Coloca a página em uma moldura: usa uma livre ou, se não houver, expulsa a mais antiga (FIFO).
    /// Retorna a moldura usada e a vítima (nula se havia moldura livre).
    /// </summary>
    public (int Moldura, OcupacaoMoldura? Vitima) CarregarPagina(BlocoControleProcesso processo, int pagina)
    {
        OcupacaoMoldura? vitima = null;
        var moldura = Array.IndexOf(_molduras, null);

        if (moldura < 0)
        {
            moldura = _ordemCarga[0];
            _ordemCarga.RemoveAt(0);
            vitima = _molduras[moldura]!;

            var entradaVitima = vitima.Processo.EspacoEnderecamento.Entrada(vitima.Pagina);
            entradaVitima.Presente = false;
            entradaVitima.Moldura = null;
            Substituicoes++;
        }

        _molduras[moldura] = new OcupacaoMoldura(processo, pagina);
        _ordemCarga.Add(moldura);

        var entrada = processo.EspacoEnderecamento.Entrada(pagina);
        entrada.Presente = true;
        entrada.Moldura = moldura;
        return (moldura, vitima);
    }

    /// <summary>Devolve à memória todas as molduras de um processo que terminou. Retorna quantas foram liberadas.</summary>
    public int LiberarMolduras(BlocoControleProcesso processo)
    {
        var liberadas = 0;
        for (var moldura = 0; moldura < _molduras.Length; moldura++)
        {
            var ocupacao = _molduras[moldura];
            if (ocupacao is null || ocupacao.Processo != processo) continue;

            var entrada = processo.EspacoEnderecamento.Entrada(ocupacao.Pagina);
            entrada.Presente = false;
            entrada.Moldura = null;
            _molduras[moldura] = null;
            _ordemCarga.Remove(moldura);
            liberadas++;
        }
        return liberadas;
    }
}
