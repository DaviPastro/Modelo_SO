# OsSimulator — Simulador didático de Sistema Operacional

Trabalho da disciplina **Sistemas Operacionais** — Engenharia de Computação, FHO (8º período).
Base teórica: TANENBAUM, A. S.; BOS, H. *Sistemas Operacionais Modernos*, 4ª ed., capítulos 1 a 5.

| Integrante | RA |
|---|---|
| Davi Furtado Pastro | 114427 |
| Gabriel Vinicius Lima | 115321 |

O simulador executa uma carga de trabalho (processos e threads descritos em JSON) sobre um **clock lógico
guiado por eventos** e modela:

- **Processos e threads** com PCB/TCB, estados (Novo, Pronto, Executando, Bloqueado, Finalizado) e troca de contexto com custo;
- **Escalonamento** substituível: **FCFS**, **Round Robin** (com quantum) e **Prioridades** (não preemptivo);
- **Entrada e saída**: disco (dispositivo de bloco) e terminal (dispositivo de caractere), com fila FCFS, interrupções e E/S bloqueante e não bloqueante;
- **Memória paginada**: tabela de páginas por processo, tradução de endereços, falta de página e substituição **FIFO**;
- **Sistema de arquivos**: árvore de diretórios, nó-i simplificado, alocação **encadeada**, tabela global de arquivos abertos e descritores por processo;
- **Log** de todos os eventos e **métricas** ao final de cada execução.

Documentação: diagrama de classes em [`UML/diagrama-classes.png`](UML/diagrama-classes.png) e relatório técnico
(artigo no padrão IEEE) em [`docs/artigo/`](<docs/artigo/OsSimulator Simulador didático de Sistema Operacional.pdf>).

---

## 1. Requisitos

- **.NET SDK 10** (`dotnet --version` deve mostrar `10.x`). Download: https://dotnet.microsoft.com/download
- Windows, Linux ou macOS. Nenhuma biblioteca externa (só a biblioteca padrão do .NET).
- Para o script de experimentos: PowerShell (já vem no Windows).

> **Windows 11 — Smart App Control.** Se aparecer `Could not load file or assembly ... Uma política de Controle de
> Aplicativo bloqueou este arquivo (0x800711C7)`, o Smart App Control está bloqueando as DLLs recém-compiladas (que não
> têm assinatura digital). Desative-o em *Segurança do Windows → Controle de aplicativos e do navegador → Configurações
> do Smart App Control*, ou execute o projeto pelo WSL. O código compila normalmente; o bloqueio ocorre só na execução.

## 2. Instalação e compilação

```bash
git clone https://github.com/DaviPastro/Modelo_SO.git
cd Modelo_SO
dotnet build
```

O projeto está dividido em três partes (`OsSimulator.sln`):

| Projeto | Conteúdo |
|---|---|
| `src/OsSimulator.Core` | Toda a simulação (núcleo, escalonadores, E/S, memória, arquivos, métricas, leitor da carga) |
| `src/OsSimulator.Cli` | Interface de linha de comando (lê parâmetros, executa e imprime log e métricas) |
| `tests/OsSimulator.Tests` | Testes automatizados (executor próprio, sem framework externo) |

## 3. Testes

```bash
dotnet run --project tests/OsSimulator.Tests
```

**Resultado esperado:** 40 linhas `[OK]` e, na última linha, `40/40 testes passaram.` (código de saída 0).

Os testes cobrem: fila de eventos e determinismo, transições de estado, troca de contexto, métricas, validação da
configuração, FCFS, Round Robin (término de quantum, preempção e restauração do contexto), prioridades (ordenação e
desempate), bloqueio e desbloqueio por E/S, fila do dispositivo, E/S não bloqueante, tradução de endereços, falta de
página, substituição FIFO, operações de arquivo (inclusive as inválidas), alocação encadeada e três testes de
integração com as cargas da pasta `workloads/` (incluindo o experimento de memória com FIFO).

## 4. Execução

```bash
dotnet run --project src/OsSimulator.Cli -- --carga <arquivo.json> [opções]
dotnet run --project src/OsSimulator.Cli -- --ajuda
```

### Parâmetros

| Opção | Significado | Padrão |
|---|---|---|
| `--carga <arquivo>` | Arquivo JSON da carga de trabalho (**obrigatório**) | — |
| `--algoritmo <nome>` | `fcfs`, `rr` ou `prioridade` | `fcfs` |
| `--quantum <n>` | Quantum do Round Robin (> 0) | `4` |
| `--troca <n>` | Custo da troca de contexto (≥ 0) | `1` |
| `--pagina <n>` | Tamanho da página (> 0) | `4` |
| `--molduras <n>` | Número de molduras da memória física (> 0) | `4` |
| `--falta-pagina <n>` | Tempo de atendimento de uma falta de página (> 0) | `5` |
| `--disco <n>` | Tempo de serviço do disco (> 0) | `6` |
| `--terminal <n>` | Tempo de serviço do terminal (> 0) | `3` |
| `--semente <n>` | Semente (registrada no log; o simulador não usa aleatoriedade) | `42` |

Parâmetros inválidos (opção desconhecida, valor não numérico, fora do intervalo, algoritmo inexistente) e cargas
inválidas são rejeitados **antes** da simulação, com mensagem objetiva (código de saída 2).

### Exemplos

```bash
# FCFS com a carga mista
dotnet run --project src/OsSimulator.Cli -- --carga workloads/carga-mista.json

# Round Robin com quantum 2 e troca de contexto custando 2
dotnet run --project src/OsSimulator.Cli -- --carga workloads/carga-mista.json --algoritmo rr --quantum 2 --troca 2

# Prioridades na carga limitada por E/S
dotnet run --project src/OsSimulator.Cli -- --carga workloads/carga-es.json --algoritmo prioridade

# Memória com apenas 3 molduras
dotnet run --project src/OsSimulator.Cli -- --carga workloads/memoria-molduras.json --molduras 3
```

### Saída

1. **Log** — uma linha por evento: `[clock] TIPO  objeto  descrição`. A primeira linha (`CONFIGURACAO`) registra
   todos os parâmetros usados. Toda mudança de estado aparece com a sua causa (ex.: `Pronto -> Executando: thread assumiu a CPU`).
   Principais tipos: `CHEGADA`, `ADMISSAO`, `INICIO_TROCA`, `FIM_TROCA`, `DESPACHO`, `EXECUCAO_CPU`, `FIM_SURTO_CPU`,
   `FIM_QUANTUM`, `PREEMPCAO`, `NOVO_QUANTUM`, `PEDIDO_ES`, `INICIO_ES`, `INTERRUPCAO`, `BLOQUEIO`, `DESBLOQUEIO`,
   `RESULTADO_ES`, `ACESSO_MEMORIA`, `FALTA_PAGINA`, `SUBSTITUICAO`, `CARGA_PAGINA`, `ARQUIVO`, `ERRO_ARQUIVO`,
   `FINALIZACAO`, `ESTADO_PROCESSO`, `FIM_PROCESSO`, `LIBERACAO_MEMORIA`, `ARQUIVOS_FECHADOS`.
2. **Métricas** — por thread (chegada, primeiro despacho, fim, CPU, espera, bloqueado, resposta, retorno), médias,
   retorno por processo, uso da CPU (carga útil × troca de contexto × ociosa), uso de cada dispositivo, memória
   (acessos, faltas, taxa de faltas, substituições), arquivos (operações válidas/inválidas, blocos), número de trocas
   de contexto e throughput.

Definições (todas no clock lógico, iguais para todas as políticas):
**espera** = soma dos intervalos na fila de prontos; **resposta** = primeiro despacho − chegada;
**retorno** = finalização − chegada; **utilização** = tempo ocupado ÷ tempo total; **throughput** = processos concluídos ÷ tempo total.

## 5. Formato da carga de trabalho (JSON)

```json
{
  "descricao": "opcional, ignorado pelo simulador",
  "processos": [
    {
      "identificador": "P1",
      "tempoChegada": 0,
      "prioridade": 1,
      "threads": [
        {
          "identificador": "T1",
          "operacoes": [
            { "tipo": "cpu", "duracao": 3 },
            { "tipo": "es", "dispositivo": "disco", "bloqueante": true },
            { "tipo": "memoria", "endereco": 13 },
            { "tipo": "arquivo", "acao": "escrever", "caminho": "/docs/a.txt", "bytes": 10 }
          ]
        }
      ]
    }
  ]
}
```

Regras validadas pelo leitor: identificadores de processo e de thread únicos e não vazios; `tempoChegada ≥ 0`;
pelo menos uma thread por processo e uma operação por thread. Prioridade: **menor número = maior prioridade**.

| `tipo` | Campos | Observações |
|---|---|---|
| `cpu` | `duracao` (> 0) | Surto de CPU. |
| `es` | `dispositivo` (`disco` ou `terminal`), `bloqueante` (opcional, padrão `true`) | Bloqueante: a thread espera a interrupção. Não bloqueante: segue executando e o resultado fica no TCB. |
| `memoria` | `endereco` (≥ 0) | Endereço **lógico**; página = endereço ÷ tamanho da página. |
| `arquivo` | `acao`, `caminho` (absoluto, começa com `/`), `bytes` (ler/escrever), `modo` (abrir: `r` ou `rw`, padrão `r`), `permissoes` (criar: `r` ou `rw`, padrão `rw`) | Ações: `criar`, `criar_diretorio`, `abrir`, `ler`, `escrever`, `fechar`, `remover`, `listar`. Ler/escrever com sucesso geram um pedido bloqueante ao disco. Operações inválidas são registradas como `ERRO_ARQUIVO` e a thread continua. |

## 6. Cargas disponíveis (`workloads/`)

| Arquivo | Finalidade |
|---|---|
| `carga-cpu.json` | Carga **limitada por CPU** (surtos longos, quase sem E/S). |
| `carga-es.json` | Carga **limitada por E/S** (surtos curtos entre pedidos ao disco e ao terminal). |
| `carga-mista.json` | Carga **mista** (cálculo, interativa, memória e arquivos). |
| `memoria-molduras.json` | Experimento de memória: páginas 1,2,3,4,1,2,5,1,2,3,4,5. |
| `fcfs-basico.json`, `es-basico.json`, `memoria-basico.json`, `arquivos-basico.json` | Cargas pequenas de **verificação manual** (abaixo). |

### Cargas de verificação manual (com os parâmetros padrão)

Resultados calculados à mão e conferidos com o simulador:

| Comando (`--carga workloads/...`) | Resultado esperado |
|---|---|
| `fcfs-basico.json` | Relógio final **7**, 2 trocas. T1: espera 0, resposta 1, retorno 4. T2: espera 3, resposta 4, retorno 6. CPU: carga útil 5 (71.4%), troca 2 (28.6%). |
| `fcfs-basico.json --algoritmo rr --quantum 2` | Relógio final **8**, 3 trocas (T1 é preemptada em 3). T1: espera 3, retorno 8. T2: espera 2, retorno 5. |
| `es-basico.json` | Relógio final **12**, 3 trocas, CPU ociosa 1. Disco 6 (50.0%), terminal 3 (25.0%). T1: bloqueado 6, retorno 12. T2: espera 2, resposta 3, retorno 7. |
| `memoria-basico.json` | 6 acessos, **4 faltas (66.7%)**, 0 substituições; relógio final 31. Com `--molduras 2`: **5 faltas, 3 substituições**. |
| `arquivos-basico.json` | Relógio final **14**, 4 trocas, 9 operações de arquivo válidas e 2 inválidas, 3 blocos usados, disco com 2 pedidos (85.7%). |

## 7. Experimentos

```powershell
powershell -ExecutionPolicy Bypass -File experimentos.ps1
```

Compila em Release, executa as 20 configurações e grava cada saída em `resultados/` e um resumo em
`resultados/resumo.txt`. A análise está em [`resultados/analise-experimentos.md`](resultados/analise-experimentos.md) e no relatório.

| Experimento | Carga | Varia | Fixo |
|---|---|---|---|
| 1 — Políticas | `carga-cpu`, `carga-es`, `carga-mista` | `fcfs`, `rr` (q=4), `prioridade` | demais parâmetros padrão |
| 2 — Quantum | `carga-mista` | RR com quantum 1, 2, 4, 8, 16 | demais parâmetros padrão |
| 3 — Memória | `memoria-molduras` | 1 a 6 molduras | demais parâmetros padrão |

## 8. Estrutura do repositório

```
Modelo_SO/
├── src/OsSimulator.Core/     # simulação (Model, Cpu, Events, SimulationEngine, Scheduling,
│                             #  Devices, Memory, FileSystem, Metrics, Configuration, WorkloadParser, Operations)
├── src/OsSimulator.Cli/      # Program.cs e LeitorArgumentos.cs
├── tests/OsSimulator.Tests/  # testes automatizados
├── workloads/                # cargas de trabalho
├── resultados/               # saídas e análise dos experimentos
├── UML/                      # diagrama de classes (final .png/.svg/.dot; preliminar .jpg)
├── docs/artigo/              # relatório técnico (artigo em PDF) e suas figuras
└── experimentos.ps1          # reprodução dos experimentos
```
