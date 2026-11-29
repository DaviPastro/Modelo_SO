namespace OsSimulator.Core;

/// <summary>
/// Núcleo da simulação: controla o clock lógico e a fila de eventos, e coordena CPU e escalonador.
/// </summary>
public sealed class MotorSimulacao
{
    private readonly IEscalonador _escalonador;
    private readonly ConfiguracaoSimulacao _configuracao;
    private readonly FilaEventos _eventos = new();
    private readonly List<EntradaLog> _registro = [];
    private readonly Dictionary<string, Dispositivo> _dispositivos;

    public MotorSimulacao(IEscalonador escalonador, ConfiguracaoSimulacao configuracao)
    {
        configuracao.Validar();
        _escalonador = escalonador;
        _configuracao = configuracao;

        // Um dispositivo de bloco e um de caractere, com tempos de serviço vindos da configuração.
        _dispositivos = new Dictionary<string, Dispositivo>(StringComparer.Ordinal)
        {
            ["disco"] = new Dispositivo("disco", TipoDispositivo.Bloco, configuracao.TempoDisco),
            ["terminal"] = new Dispositivo("terminal", TipoDispositivo.Caractere, configuracao.TempoTerminal),
        };

        Memoria = new GerenciadorMemoria(configuracao.TamanhoPagina, configuracao.NumeroMolduras);
    }

    public int Relogio { get; private set; }
    public Cpu Cpu { get; } = new();
    public IReadOnlyList<EntradaLog> Registro => _registro;
    public IReadOnlyCollection<Dispositivo> Dispositivos => _dispositivos.Values;
    public GerenciadorMemoria Memoria { get; }
    public SistemaArquivos Arquivos { get; } = new();

    // ---------------------------------------------------------------- laço principal

    public void Executar(CargaTrabalho carga)
    {
        Registrar("CONFIGURACAO", "SIM", _configuracao.Descrever());

        var processosOrdenados = carga.Processos
            .OrderBy(p => p.TempoChegada)
            .ThenBy(p => p.Identificador, StringComparer.Ordinal);

        foreach (var processo in processosOrdenados)
            _eventos.Enfileirar(new EventoSimulacao(processo.TempoChegada, TipoEvento.ChegadaProcesso, processo));

        while (_eventos.Quantidade > 0)
        {
            var evento = _eventos.Retirar();
            Relogio = evento.Tempo;          // o clock "pula" direto para o próximo evento
            Processar(evento);
            IniciarTrocaDeContextoSeCpuLivre();
        }
    }

    private void Processar(EventoSimulacao evento)
    {
        switch (evento.Tipo)
        {
            case TipoEvento.ChegadaProcesso: TratarChegada(evento.Processo); break;
            case TipoEvento.FimTrocaContexto: TratarFimTrocaContexto(evento.Thread!); break;
            case TipoEvento.FimSurtoCpu: TratarFimSurtoCpu(evento.Thread!); break;
            case TipoEvento.FimQuantum: TratarFimQuantum(evento.Thread!); break;
            case TipoEvento.InterrupcaoEs: TratarInterrupcaoEs(evento.Dispositivo!); break;
            case TipoEvento.FimFaltaPagina: TratarFimFaltaPagina(evento.Thread!, evento.Pagina!.Value); break;
            default: throw new InvalidOperationException($"Evento desconhecido: {evento.Tipo}");
        }
    }

    // ---------------------------------------------------------------- tratadores de evento

    private void TratarChegada(BlocoControleProcesso processo)
    {
        processo.TempoCriacao = Relogio;
        Registrar("CHEGADA", processo.Identificador,
            $"processo chegou (prioridade {processo.Prioridade}, {processo.Threads.Count} thread(s))");

        foreach (var thread in processo.Threads.OrderBy(t => t.Identificador, StringComparer.Ordinal))
            ColocarNaFilaDeProntos(thread, "ADMISSAO", "thread entrou na fila de prontos");
    }

    private void IniciarTrocaDeContextoSeCpuLivre()
    {
        if (!Cpu.Livre) return;
        var proxima = _escalonador.SelecionarProxima();
        if (proxima is null) return;

        // A thread saiu da fila de prontos: fecha o intervalo de espera que estava aberto.
        proxima.TempoEspera += Relogio - proxima.InicioEsperaAtual!.Value;
        proxima.InicioEsperaAtual = null;

        var custo = _configuracao.CustoTrocaContexto;
        Cpu.IniciarTrocaDeContexto(proxima, custo);
        Registrar("INICIO_TROCA", proxima.Identificador, $"CPU carregando o contexto da thread (custo {custo})");
        _eventos.Enfileirar(new EventoSimulacao(Relogio + custo, TipoEvento.FimTrocaContexto, proxima.Processo, proxima));
    }

    private void TratarFimTrocaContexto(BlocoControleThread thread)
    {
        Cpu.ConcluirTrocaDeContexto();
        Registrar("FIM_TROCA", thread.Identificador,
            $"contexto restaurado da pilha lógica (PC={Cpu.Registradores!.ContadorPrograma}, restante={Cpu.Registradores.TempoRestante})");
        MudarEstado(thread, EstadoThread.Executando, "DESPACHO", "thread assumiu a CPU");
        thread.TempoPrimeiroDespacho ??= Relogio;   // só grava na primeira vez
        ExecutarOperacaoAtual(thread);
    }

    private void TratarFimSurtoCpu(BlocoControleThread thread)
    {
        if (Cpu.ThreadAtual != thread || Cpu.EmTrocaDeContexto)
            throw new InvalidOperationException($"Fim de surto para {thread.Identificador}, que não está executando.");

        var registradores = Cpu.Registradores!;
        Cpu.RegistrarTempoUtil(registradores.TempoRestante);
        thread.TempoCpu += registradores.TempoRestante;
        registradores.TempoRestante = 0;
        registradores.ContadorPrograma++;
        thread.Processo.ContadorProgramaLogico++;
        Registrar("FIM_SURTO_CPU", thread.Identificador, $"surto concluído (PC agora = {registradores.ContadorPrograma})");
        ExecutarOperacaoAtual(thread);
    }

    /// <summary>O quantum acabou mas o surto não: a thread usou uma fatia inteira e ainda resta trabalho.</summary>
    private void TratarFimQuantum(BlocoControleThread thread)
    {
        if (Cpu.ThreadAtual != thread || Cpu.EmTrocaDeContexto)
            throw new InvalidOperationException($"Fim de quantum para {thread.Identificador}, que não está executando.");

        var quantum = _escalonador.Quantum!.Value;
        var registradores = Cpu.Registradores!;
        Cpu.RegistrarTempoUtil(quantum);
        thread.TempoCpu += quantum;
        registradores.TempoRestante -= quantum;

        if (!_escalonador.PossuiThreadsProntas)
        {
            // Ninguém esperando: não faz sentido pagar uma troca de contexto. A thread ganha outro quantum.
            Registrar("NOVO_QUANTUM", thread.Identificador,
                $"quantum esgotado, mas a fila de prontos está vazia (restante={registradores.TempoRestante})");
            ExecutarOperacaoAtual(thread);
            return;
        }

        // Preempção: salva o contexto na pilha lógica e devolve a thread ao FIM da fila.
        Registrar("FIM_QUANTUM", thread.Identificador,
            $"quantum de {quantum} esgotado; contexto salvo na pilha lógica (PC={registradores.ContadorPrograma}, restante={registradores.TempoRestante})");
        Cpu.SalvarContextoELiberar();
        ColocarNaFilaDeProntos(thread, "PREEMPCAO", "quantum esgotado, thread volta ao fim da fila");
    }

    /// <summary>
    /// Interrupção simulada: o dispositivo terminou o pedido que estava atendendo (Tanenbaum, seção 5.1.5).
    /// O "tratador de interrupção" acorda quem esperava (ou guarda o resultado) e inicia o próximo pedido da fila.
    /// </summary>
    private void TratarInterrupcaoEs(Dispositivo dispositivo)
    {
        var requisicao = dispositivo.Concluir();
        var thread = requisicao.Thread;
        Registrar("INTERRUPCAO", dispositivo.Nome, $"operação de {thread.Identificador} concluída");

        if (requisicao.Bloqueante)
        {
            Desbloquear(thread, $"{dispositivo.Nome} concluiu a operação");
        }
        else
        {
            thread.ResultadosEs.Add(new ResultadoEs(dispositivo.Nome, requisicao.TempoSolicitacao, Relogio));
            Registrar("RESULTADO_ES", thread.Identificador,
                $"resultado de {dispositivo.Nome} guardado no TCB (a thread não precisou esperar)");
        }

        if (dispositivo.IniciarProximo())
            IniciarServicoEs(dispositivo);
    }

    /// <summary>
    /// Terminou o atendimento da falta de página: carrega a página (em moldura livre ou expulsando
    /// a mais antiga, FIFO), atualiza a tabela de páginas e desbloqueia a thread.
    /// </summary>
    private void TratarFimFaltaPagina(BlocoControleThread thread, int pagina)
    {
        var processo = thread.Processo;
        var entrada = processo.EspacoEnderecamento.TabelaPaginas[pagina];

        if (entrada.Presente)
        {
            // Outra thread do mesmo processo já trouxe esta página enquanto esta esperava.
            Registrar("CARGA_PAGINA", processo.Identificador,
                $"página {pagina} já estava carregada na moldura {entrada.Moldura} por outra thread");
        }
        else
        {
            var (moldura, vitima) = Memoria.CarregarPagina(processo, pagina);
            if (vitima is not null)
                Registrar("SUBSTITUICAO", "MEM",
                    $"FIFO: moldura {moldura} tinha {vitima.Processo.Identificador}/página {vitima.Pagina} (a mais antiga), que foi expulsa");
            Registrar("CARGA_PAGINA", processo.Identificador, $"página {pagina} carregada na moldura {moldura}");
        }

        Desbloquear(thread, $"página {pagina} disponível na memória");
    }

    // ---------------------------------------------------------------- execução das operações

    /// <summary>Olha a operação apontada pelo PC e decide o que fazer com ela.</summary>
    private void ExecutarOperacaoAtual(BlocoControleThread thread)
    {
        var registradores = Cpu.Registradores!;
        if (registradores.ContadorPrograma >= thread.Operacoes.Count)
        {
            FinalizarThread(thread);
            return;
        }

        var operacao = thread.Operacoes[registradores.ContadorPrograma];
        switch (operacao)
        {
            case OperacaoCpu operacaoCpu:
                if (registradores.TempoRestante == 0)
                    registradores.TempoRestante = operacaoCpu.Duracao;
                AgendarFatiaDeCpu(thread, registradores);
                break;

            case OperacaoEs operacaoEs:
                SolicitarEs(thread, operacaoEs);
                break;

            case OperacaoMemoria operacaoMemoria:
                AcessarMemoria(thread, operacaoMemoria);
                break;

            case OperacaoArquivo operacaoArquivo:
                ExecutarOperacaoArquivo(thread, operacaoArquivo);
                break;

            default:
                throw new InvalidOperationException($"Operação não suportada: {operacao}");
        }
    }

    /// <summary>
    /// Decide até quando a thread roda agora. Sem quantum (FCFS, prioridade) ou se o que resta cabe no quantum:
    /// agenda o fim do surto. Caso contrário: agenda o fim do quantum (preempção).
    /// </summary>
    private void AgendarFatiaDeCpu(BlocoControleThread thread, ContextoCpu registradores)
    {
        var quantum = _escalonador.Quantum;
        var restante = registradores.TempoRestante;

        if (quantum is null || restante <= quantum)
        {
            Registrar("EXECUCAO_CPU", thread.Identificador, $"executando surto de CPU por {restante} unidade(s)");
            _eventos.Enfileirar(new EventoSimulacao(Relogio + restante, TipoEvento.FimSurtoCpu, thread.Processo, thread));
        }
        else
        {
            Registrar("EXECUCAO_CPU", thread.Identificador, $"executando fatia de {quantum} de um surto que ainda precisa de {restante}");
            _eventos.Enfileirar(new EventoSimulacao(Relogio + quantum.Value, TipoEvento.FimQuantum, thread.Processo, thread));
        }
    }

    /// <summary>
    /// A thread pede E/S. O PC avança já agora (o pedido foi emitido), então, quando ela voltar à CPU,
    /// continuará na operação seguinte.
    /// </summary>
    private void SolicitarEs(BlocoControleThread thread, OperacaoEs operacao)
    {
        Cpu.Registradores!.ContadorPrograma++;
        thread.Processo.ContadorProgramaLogico++;
        PedirDispositivo(thread, _dispositivos[operacao.Dispositivo], operacao.Bloqueante);
    }

    /// <summary>
    /// Coloca o pedido na fila do dispositivo e decide o que acontece com a thread.
    /// Usado pela operação de E/S e pelas leituras/escritas do sistema de arquivos (que usam o disco).
    /// </summary>
    private void PedirDispositivo(BlocoControleThread thread, Dispositivo dispositivo, bool bloqueante)
    {
        var modo = bloqueante ? "bloqueante" : "não bloqueante";
        var situacao = dispositivo.Ocupado
            ? $"{dispositivo.Nome} ocupado atendendo {dispositivo.EmAtendimento!.Thread.Identificador}"
            : $"{dispositivo.Nome} livre";
        Registrar("PEDIDO_ES", thread.Identificador,
            $"pedido {modo} ao {dispositivo.Nome} ({dispositivo.Tipo}); {situacao}; pedidos esperando na fila: {dispositivo.TamanhoFila}");

        if (dispositivo.Enfileirar(new RequisicaoEs(thread, bloqueante, Relogio)))
            IniciarServicoEs(dispositivo);

        if (bloqueante)
        {
            // Sai da CPU guardando o contexto e fica Bloqueada até a interrupção do dispositivo.
            Bloquear(thread, $"aguardando o {dispositivo.Nome}");
        }
        else
        {
            // Não espera: segue para a próxima operação sem sair da CPU (sem espera ativa).
            ExecutarOperacaoAtual(thread);
        }
    }

    /// <summary>
    /// Operação no sistema de arquivos. Os metadados (nó-i, diretórios, descritores) mudam na hora;
    /// leitura e escrita com sucesso ainda precisam do disco, então geram um pedido bloqueante a ele.
    /// Operação inválida é como uma chamada de sistema que devolve erro: registra e a thread segue.
    /// </summary>
    private void ExecutarOperacaoArquivo(BlocoControleThread thread, OperacaoArquivo operacao)
    {
        var processo = thread.Processo;
        var resultado = Arquivos.Executar(processo, operacao, Relogio);
        Cpu.Registradores!.ContadorPrograma++;
        processo.ContadorProgramaLogico++;

        if (!resultado.Sucesso)
        {
            Registrar("ERRO_ARQUIVO", thread.Identificador, $"{operacao.Acao}: {resultado.Mensagem}");
            ExecutarOperacaoAtual(thread);
            return;
        }

        Registrar("ARQUIVO", thread.Identificador, $"{operacao.Acao}: {resultado.Mensagem}");
        if (resultado.UsaDisco)
            PedirDispositivo(thread, _dispositivos["disco"], bloqueante: true);
        else
            ExecutarOperacaoAtual(thread);
    }

    /// <summary>O dispositivo começa a atender o pedido da vez e agenda a interrupção de conclusão.</summary>
    private void IniciarServicoEs(Dispositivo dispositivo)
    {
        var requisicao = dispositivo.EmAtendimento!;
        Registrar("INICIO_ES", dispositivo.Nome,
            $"atendendo {requisicao.Thread.Identificador} por {dispositivo.TempoServico} unidade(s)");
        _eventos.Enfileirar(new EventoSimulacao(
            Relogio + dispositivo.TempoServico, TipoEvento.InterrupcaoEs,
            requisicao.Thread.Processo, requisicao.Thread, dispositivo));
    }

    /// <summary>
    /// Acesso a um endereço lógico. Acerto: o acesso é imediato e a thread segue.
    /// Falta: a thread bloqueia SEM avançar o PC, para refazer o mesmo acesso quando a página chegar
    /// (a instrução que causou a falta é reiniciada — Tanenbaum, seção 3.6.2).
    /// </summary>
    private void AcessarMemoria(BlocoControleThread thread, OperacaoMemoria operacao)
    {
        var processo = thread.Processo;
        var traducao = Memoria.Traduzir(processo, operacao.Endereco);

        if (traducao.Acerto)
        {
            Registrar("ACESSO_MEMORIA", thread.Identificador,
                $"acerto: lógico {traducao.EnderecoLogico} = página {traducao.Pagina} + deslocamento {traducao.Deslocamento} -> moldura {traducao.Moldura} -> físico {traducao.EnderecoFisico}");
            Cpu.Registradores!.ContadorPrograma++;
            processo.ContadorProgramaLogico++;
            ExecutarOperacaoAtual(thread);
            return;
        }

        processo.FaltasPagina++;
        Registrar("FALTA_PAGINA", thread.Identificador,
            $"lógico {traducao.EnderecoLogico} = página {traducao.Pagina} (ausente); atendimento leva {_configuracao.TempoFaltaPagina}");
        Bloquear(thread, $"aguardando a página {traducao.Pagina}");
        _eventos.Enfileirar(new EventoSimulacao(
            Relogio + _configuracao.TempoFaltaPagina, TipoEvento.FimFaltaPagina, processo, thread, Pagina: traducao.Pagina));
    }

    /// <summary>Tira a thread da CPU guardando o contexto e a deixa Bloqueada (usado por E/S e falta de página).</summary>
    private void Bloquear(BlocoControleThread thread, string motivo)
    {
        Cpu.SalvarContextoELiberar();
        thread.InicioBloqueioAtual = Relogio;
        MudarEstado(thread, EstadoThread.Bloqueado, "BLOQUEIO", motivo);
    }

    /// <summary>Fecha o intervalo bloqueado e devolve a thread à fila de prontos (usado por E/S e falta de página).</summary>
    private void Desbloquear(BlocoControleThread thread, string motivo)
    {
        thread.TempoBloqueado += Relogio - thread.InicioBloqueioAtual!.Value;
        thread.InicioBloqueioAtual = null;
        ColocarNaFilaDeProntos(thread, "DESBLOQUEIO", motivo);
    }

    private void FinalizarThread(BlocoControleThread thread)
    {
        Cpu.Liberar();
        thread.TempoFinalizacao = Relogio;
        MudarEstado(thread, EstadoThread.Finalizado, "FINALIZACAO", "todas as operações foram concluídas");
    }

    // ---------------------------------------------------------------- utilitários

    /// <summary>
    /// Toda entrada na fila de prontos passa por aqui: muda o estado, abre o intervalo de espera
    /// e entrega a thread ao escalonador. Será reaproveitado na preempção (etapa 3) e no fim de E/S (etapa 4).
    /// </summary>
    private void ColocarNaFilaDeProntos(BlocoControleThread thread, string tipoEvento, string motivo)
    {
        MudarEstado(thread, EstadoThread.Pronto, tipoEvento, motivo);
        thread.InicioEsperaAtual = Relogio;
        _escalonador.Enfileirar(thread);
    }

    /// <summary>
    /// Único lugar onde o estado de uma thread muda. Registra a transição no log e,
    /// se o estado do processo mudar em consequência, registra isso também.
    /// </summary>
    private void MudarEstado(BlocoControleThread thread, EstadoThread novoEstado, string tipoEvento, string motivo)
    {
        var estadoAnterior = thread.Estado;
        thread.Estado = novoEstado;
        Registrar(tipoEvento, thread.Identificador, $"{estadoAnterior} -> {novoEstado}: {motivo}");

        var processo = thread.Processo;
        var estadoAnteriorProcesso = processo.Estado;
        if (processo.AtualizarEstado())
        {
            if (processo.Estado == EstadoProcesso.Finalizado)
                processo.TempoFinalizacao = Relogio;

            var tipo = processo.Estado == EstadoProcesso.Finalizado ? "FIM_PROCESSO" : "ESTADO_PROCESSO";
            Registrar(tipo, processo.Identificador,
                $"{estadoAnteriorProcesso} -> {processo.Estado}: causado por {tipoEvento} de {thread.Identificador}");

            if (processo.Estado == EstadoProcesso.Finalizado)
            {
                var liberadas = Memoria.LiberarMolduras(processo);
                if (liberadas > 0)
                    Registrar("LIBERACAO_MEMORIA", processo.Identificador, $"{liberadas} moldura(s) devolvida(s) à memória");

                var fechados = Arquivos.FecharTodos(processo);
                if (fechados > 0)
                    Registrar("ARQUIVOS_FECHADOS", processo.Identificador, $"{fechados} descritor(es) que ficaram abertos foram fechados");
            }
        }
    }

    private void Registrar(string tipo, string sujeito, string descricao) =>
        _registro.Add(new EntradaLog(Relogio, tipo, sujeito, descricao));
}
