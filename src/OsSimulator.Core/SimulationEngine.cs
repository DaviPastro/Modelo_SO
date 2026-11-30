namespace OsSimulator.Core;

// Motor: relógio lógico, fila de eventos, tratadores (mecanismo)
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

        // disco (bloco) e terminal (caractere)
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

        // semente: só eventos de chegada
        foreach (var processo in processosOrdenados)
            _eventos.Enfileirar(new EventoSimulacao(processo.TempoChegada, TipoEvento.ChegadaProcesso, processo));

        // laço: até a fila esvaziar
        while (_eventos.Quantidade > 0)
        {
            var evento = _eventos.Retirar();
            Relogio = evento.Tempo;   // relógio salta para o evento
            Processar(evento);
            IniciarTrocaDeContextoSeCpuLivre();   // CPU livre? escalona
        }
    }

    // evento -> tratador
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

    // chegada: Novo -> Pronto
    private void TratarChegada(BlocoControleProcesso processo)
    {
        processo.TempoCriacao = Relogio;
        Registrar("CHEGADA", processo.Identificador,
            $"processo chegou (prioridade {processo.Prioridade}, {processo.Threads.Count} thread(s))");

        foreach (var thread in processo.Threads.OrderBy(t => t.Identificador, StringComparer.Ordinal))
            ColocarNaFilaDeProntos(thread, "ADMISSAO", "thread entrou na fila de prontos");
    }

    // política escolhe; agenda FimTrocaContexto
    private void IniciarTrocaDeContextoSeCpuLivre()
    {
        if (!Cpu.Livre) return;
        var proxima = _escalonador.SelecionarProxima();
        if (proxima is null) return;

        // fecha a espera na seleção (troca não é espera)
        proxima.TempoEspera += Relogio - proxima.InicioEsperaAtual!.Value;
        proxima.InicioEsperaAtual = null;

        var custo = _configuracao.CustoTrocaContexto;
        Cpu.IniciarTrocaDeContexto(proxima, custo);
        Registrar("INICIO_TROCA", proxima.Identificador, $"CPU carregando o contexto da thread (custo {custo})");
        _eventos.Enfileirar(new EventoSimulacao(Relogio + custo, TipoEvento.FimTrocaContexto, proxima.Processo, proxima));
    }

    // POP + despacho
    private void TratarFimTrocaContexto(BlocoControleThread thread)
    {
        Cpu.ConcluirTrocaDeContexto();
        Registrar("FIM_TROCA", thread.Identificador,
            $"contexto restaurado da pilha lógica (PC={Cpu.Registradores!.ContadorPrograma}, restante={Cpu.Registradores.TempoRestante})");
        MudarEstado(thread, EstadoThread.Executando, "DESPACHO", "thread assumiu a CPU");
        thread.TempoPrimeiroDespacho ??= Relogio;   // só o 1º despacho (resposta)
        ExecutarOperacaoAtual(thread);
    }

    // surto concluído: PC++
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

    // RR: quantum esgotado, surto não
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
            // fila vazia: novo quantum sem troca
            Registrar("NOVO_QUANTUM", thread.Identificador,
                $"quantum esgotado, mas a fila de prontos está vazia (restante={registradores.TempoRestante})");
            ExecutarOperacaoAtual(thread);
            return;
        }

        // preempção: PUSH e volta ao fim da fila
        Registrar("FIM_QUANTUM", thread.Identificador,
            $"quantum de {quantum} esgotado; contexto salvo na pilha lógica (PC={registradores.ContadorPrograma}, restante={registradores.TempoRestante})");
        Cpu.SalvarContextoELiberar();
        ColocarNaFilaDeProntos(thread, "PREEMPCAO", "quantum esgotado, thread volta ao fim da fila");
    }

    // interrupção: acorda a thread (ou guarda resultado) e inicia o próximo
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

    // fim da falta: carrega página (FIFO) e desbloqueia
    private void TratarFimFaltaPagina(BlocoControleThread thread, int pagina)
    {
        var processo = thread.Processo;
        var entrada = processo.EspacoEnderecamento.TabelaPaginas[pagina];

        if (entrada.Presente)
        {
            // outra thread do processo já carregou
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

    // executa a operação apontada pelo PC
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
                if (registradores.TempoRestante == 0)   // 0 = surto novo; senão retoma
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

    // sem quantum ou cabe: FimSurtoCpu; senão: FimQuantum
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

    // E/S: PC avança já no pedido
    private void SolicitarEs(BlocoControleThread thread, OperacaoEs operacao)
    {
        Cpu.Registradores!.ContadorPrograma++;
        thread.Processo.ContadorProgramaLogico++;
        PedirDispositivo(thread, _dispositivos[operacao.Dispositivo], operacao.Bloqueante);
    }

    // pedido ao dispositivo (E/S e arquivos)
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
            // bloqueante: espera a interrupção
            Bloquear(thread, $"aguardando o {dispositivo.Nome}");
        }
        else
        {
            // não bloqueante: segue na CPU
            ExecutarOperacaoAtual(thread);
        }
    }

    // arquivo: erro segue; ler/escrever -> disco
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

    // agenda InterrupcaoEs (agora + serviço)
    private void IniciarServicoEs(Dispositivo dispositivo)
    {
        var requisicao = dispositivo.EmAtendimento!;
        Registrar("INICIO_ES", dispositivo.Nome,
            $"atendendo {requisicao.Thread.Identificador} por {dispositivo.TempoServico} unidade(s)");
        _eventos.Enfileirar(new EventoSimulacao(
            Relogio + dispositivo.TempoServico, TipoEvento.InterrupcaoEs,
            requisicao.Thread.Processo, requisicao.Thread, dispositivo));
    }

    // memória: acerto segue; falta bloqueia SEM PC++ (reinício)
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

    // bloqueio único: PUSH + Bloqueado
    private void Bloquear(BlocoControleThread thread, string motivo)
    {
        Cpu.SalvarContextoELiberar();
        thread.InicioBloqueioAtual = Relogio;
        MudarEstado(thread, EstadoThread.Bloqueado, "BLOQUEIO", motivo);
    }

    // fecha bloqueio e volta a Pronto
    private void Desbloquear(BlocoControleThread thread, string motivo)
    {
        thread.TempoBloqueado += Relogio - thread.InicioBloqueioAtual!.Value;
        thread.InicioBloqueioAtual = null;
        ColocarNaFilaDeProntos(thread, "DESBLOQUEIO", motivo);
    }

    // thread terminou: libera CPU sem salvar
    private void FinalizarThread(BlocoControleThread thread)
    {
        Cpu.Liberar();
        thread.TempoFinalizacao = Relogio;
        MudarEstado(thread, EstadoThread.Finalizado, "FINALIZACAO", "todas as operações foram concluídas");
    }

    // ---------------------------------------------------------------- utilitários

    // única entrada na fila de prontos: estado + espera + escalonador
    private void ColocarNaFilaDeProntos(BlocoControleThread thread, string tipoEvento, string motivo)
    {
        MudarEstado(thread, EstadoThread.Pronto, tipoEvento, motivo);
        thread.InicioEsperaAtual = Relogio;
        _escalonador.Enfileirar(thread);
    }

    // único ponto que muda estado; registra a causa no log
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
                // processo finalizado: libera memória e fecha arquivos
                var liberadas = Memoria.LiberarMolduras(processo);
                if (liberadas > 0)
                    Registrar("LIBERACAO_MEMORIA", processo.Identificador, $"{liberadas} moldura(s) devolvida(s) à memória");

                var fechados = Arquivos.FecharTodos(processo);
                if (fechados > 0)
                    Registrar("ARQUIVOS_FECHADOS", processo.Identificador, $"{fechados} descritor(es) que ficaram abertos foram fechados");
            }
        }
    }

    // grava linha no log com o relógio atual
    private void Registrar(string tipo, string sujeito, string descricao) =>
        _registro.Add(new EntradaLog(Relogio, tipo, sujeito, descricao));
}
