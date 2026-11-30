namespace OsSimulator.Core;

// Entrada da tabela de páginas: presente? moldura?
public sealed class EntradaTabelaPaginas
{
    public bool Presente { get; internal set; }
    public int? Moldura { get; internal set; }
}

// Tabela de páginas; entrada criada sob demanda (ausente)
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

// ocupante da moldura (processo, página)
public sealed record OcupacaoMoldura(BlocoControleProcesso Processo, int Pagina);

// tradução; Moldura null = falta
public sealed record Traducao(int EnderecoLogico, int Pagina, int Deslocamento, int? Moldura, int? EnderecoFisico)
{
    public bool Acerto => Moldura is not null;
}

// Memória física: molduras + substituição FIFO
public sealed class GerenciadorMemoria
{
    private readonly OcupacaoMoldura?[] _molduras;

    // FIFO: [0] = mais antiga = próxima vítima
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

    // lógico -> (página, deslocamento) -> físico
    public Traducao Traduzir(BlocoControleProcesso processo, int enderecoLogico)
    {
        var pagina = enderecoLogico / TamanhoPagina;   // página = endereço / tamanho
        var deslocamento = enderecoLogico % TamanhoPagina;   // deslocamento = resto
        var entrada = processo.EspacoEnderecamento.Entrada(pagina);

        // ausente: falta de página
        if (!entrada.Presente)
        {
            Faltas++;
            return new Traducao(enderecoLogico, pagina, deslocamento, null, null);
        }

        AcessosConcluidos++;
        var moldura = entrada.Moldura!.Value;
        return new Traducao(enderecoLogico, pagina, deslocamento, moldura, moldura * TamanhoPagina + deslocamento);
    }

    // carrega página: moldura livre ou vítima FIFO
    public (int Moldura, OcupacaoMoldura? Vitima) CarregarPagina(BlocoControleProcesso processo, int pagina)
    {
        OcupacaoMoldura? vitima = null;
        var moldura = Array.IndexOf(_molduras, null);

        if (moldura < 0)
        {
            moldura = _ordemCarga[0];   // vítima FIFO
            _ordemCarga.RemoveAt(0);
            vitima = _molduras[moldura]!;

            var entradaVitima = vitima.Processo.EspacoEnderecamento.Entrada(vitima.Pagina);
            entradaVitima.Presente = false;   // vítima sai da tabela do dono
            entradaVitima.Moldura = null;
            Substituicoes++;
        }

        _molduras[moldura] = new OcupacaoMoldura(processo, pagina);
        _ordemCarga.Add(moldura);   // entra no fim da fila FIFO

        var entrada = processo.EspacoEnderecamento.Entrada(pagina);
        entrada.Presente = true;
        entrada.Moldura = moldura;
        return (moldura, vitima);
    }

    // libera molduras do processo finalizado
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
