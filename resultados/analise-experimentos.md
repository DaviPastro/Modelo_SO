# Análise dos experimentos

Saídas completas em `resultados/exp*.txt`; resumo em `resultados/resumo.txt`.
Reprodução: `powershell -ExecutionPolicy Bypass -File experimentos.ps1`.

**Parâmetros mantidos constantes em todas as execuções** (exceto o que cada experimento varia):
troca de contexto = 1, página = 4, molduras = 4, falta de página = 5, disco = 6, terminal = 3, semente = 42, quantum = 4 (quando RR).

---

## Experimento 1 — FCFS × Round Robin × Prioridade (mesma carga)

Médias por thread; "CPU útil / troca / ociosa" em % do tempo total.

| Carga | Política | Tempo total | Espera | Resposta | Retorno | Trocas | CPU útil | Troca | Ociosa | Throughput |
|---|---|---|---|---|---|---|---|---|---|---|
| CPU | FCFS | 63 | 23,20 | 24,20 | 35,80 | 6 | 82,5% | 9,5% | 7,9% | 0,063 |
| CPU | RR (q=4) | 66 | 36,40 | **9,40** | 50,60 | 14 | 78,8% | 21,2% | 0,0% | 0,061 |
| CPU | Prioridade | 63 | 23,20 | 24,20 | 35,80 | 6 | 82,5% | 9,5% | 7,9% | 0,063 |
| E/S | FCFS | 39 | 4,00 | 3,50 | 31,75 | 14 | 38,5% | 35,9% | 25,6% | 0,103 |
| E/S | RR (q=4) | 39 | 4,00 | 3,50 | 31,75 | 14 | 38,5% | 35,9% | 25,6% | 0,103 |
| E/S | Prioridade | 40 | 4,75 | 3,50 | 32,00 | 14 | 37,5% | 35,0% | 27,5% | 0,100 |
| Mista | FCFS | 87 | 43,00 | 3,00 | 68,83 | 20 | 74,7% | 23,0% | 2,3% | 0,057 |
| Mista | RR (q=4) | 94 | 47,17 | 3,00 | 74,50 | 29 | 69,1% | 30,9% | 0,0% | 0,053 |
| Mista | Prioridade | 85 | **25,17** | 12,00 | **50,67** | 20 | 76,5% | 23,5% | 0,0% | 0,059 |

**Interpretação**

- **Carga CPU.** O RR melhora muito a **resposta** (24,2 → 9,4): toda thread recebe a CPU logo, em vez de esperar
  surtos longos de 10 a 16 unidades terminarem. O preço é o **retorno** (35,8 → 50,6) e a **sobrecarga** (6 → 14 trocas,
  9,5% → 21,2% do tempo): as threads se revezam e todas terminam mais tarde. É o comportamento esperado do RR
  (Tanenbaum, 2.4.5). A CPU ociosa do FCFS (5 unidades) é a falta de página de T5, que no fim da execução não tinha
  ninguém para ocupar a CPU; no RR essa espera se sobrepôs ao trabalho das outras threads.
- **FCFS = Prioridade na carga CPU.** Não é erro: P1 (prioridade 3, a pior) chegou **sozinho** e, como a política é
  **não preemptiva**, rodou até o fim. Quando terminou (t=17), a ordem por prioridade dos demais (P2=1, P3=2, P4=4)
  coincidiu com a ordem de chegada. Mostra uma limitação da prioridade não preemptiva: um processo de baixa
  prioridade que já está na CPU não é interrompido.
- **Carga E/S.** FCFS e RR deram resultados **idênticos**: nenhum surto passa de 2 unidades, então o quantum 4 nunca
  se esgota e o RR nunca preempta — vira FCFS. O gargalo não é a CPU (só 38,5% útil) e sim o **disco (92,3% ocupado)**;
  a troca de contexto pesa 35,9% porque cada surto curto exige um despacho. Por terminar rápido, essa carga tem o
  maior throughput.
- **Carga mista.** A **prioridade** teve o melhor retorno médio (50,67) e a menor espera (25,17), porque favorece as
  threads interativas e curtas (P2 e P4, prioridade 1): o retorno de P2 cai de 67 (FCFS) para **18**. O custo aparece
  em quem tem prioridade baixa: T6 (P5, prioridade 4) tem resposta de **52** contra 5 no FCFS — é a tendência à
  **inanição**, que só não vira espera infinita porque a carga é finita. Por isso a resposta média piora (12,0).
  O RR teve o pior retorno (74,5) por causa das 29 trocas (30,9% do tempo).

---

## Experimento 2 — Efeito do quantum no Round Robin (carga mista)

| Quantum | Tempo total | Trocas | Troca (% tempo) | CPU útil | Espera | Resposta | Retorno | Retorno T3 (editor) | Retorno T5 (interativo) | Retorno T6 (lote) |
|---|---|---|---|---|---|---|---|---|---|---|
| 1 | 134 | 66 | 49,3% | 48,5% | 51,33 | 2,67 | 84,17 | **31** | **57** | 126 |
| 2 | 109 | 41 | 37,6% | 59,6% | 46,67 | 3,00 | 76,00 | 34 | 67 | 104 |
| 4 | 94 | 29 | 30,9% | 69,1% | 47,17 | 3,00 | 74,50 | 49 | 76 | 86 |
| 8 | 88 | 21 | 23,9% | 73,9% | 43,83 | 3,00 | 69,83 | 62 | 85 | 69 |
| 16 | 87 | 20 | 23,0% | 74,7% | 43,00 | 3,00 | 68,83 | 67 | 84 | **54** |

**Interpretação**

- **Quantum pequeno = muita sobrecarga.** Com quantum 1, quase metade do tempo (49,3%) é troca de contexto: são
  66 trocas para 65 unidades de trabalho útil. O tempo total sobe de 87 para 134 e o throughput cai de 0,057 para 0,037.
  Com custo de troca 1, um quantum de 1 gasta tanto tempo trocando quanto executando (Tanenbaum, 2.4.5).
- **Quantum grande = RR vira FCFS.** Com quantum 16 os resultados são **idênticos ao FCFS** do Experimento 1
  (tempo 87, 20 trocas, retorno 68,83): o maior surto da carga tem 15 unidades, então nenhuma thread é preemptada.
- **Quem ganha com quantum pequeno são as threads curtas/interativas.** T3 (editor) termina em 31 com quantum 1
  contra 67 com quantum 16; T5 (interativo), 57 contra 84. As threads longas perdem: T6 (lote) vai de 54 para 126.
  O retorno **médio** piora porque, com custo de troca 1, a sobrecarga domina.
- **Efeito cruzado com a memória.** Com quantum 8 houve 2 substituições de página em vez de 1: a ordem de execução
  mudou a ordem dos acessos à memória, e o FIFO expulsou páginas diferentes. Escalonamento e memória interagem.
- **Compromisso:** um quantum entre 4 e 8 mantém a resposta baixa (3,0) com sobrecarga moderada (24–31%).

---

## Experimento 3 — Número de molduras × faltas de página (FIFO)

Carga `memoria-molduras.json`: um processo acessa as páginas 1, 2, 3, 4, 1, 2, 5, 1, 2, 3, 4, 5 (12 acessos).
Varia apenas o número de molduras.

| Molduras | Faltas | Taxa de faltas | Substituições | Tempo bloqueado | Tempo total |
|---|---|---|---|---|---|
| 1 | 12 | 100,0% | 11 | 60 | 74 |
| 2 | 12 | 100,0% | 10 | 60 | 74 |
| 3 | **9** | 75,0% | 6 | 45 | 56 |
| 4 | **10** | 83,3% | 6 | 50 | 62 |
| 5 | 5 | 41,7% | 0 | 25 | 32 |
| 6 | 5 | 41,7% | 0 | 25 | 32 |

Os valores coincidem com o cálculo manual da política FIFO para essa sequência.

**Interpretação**

- **Mais molduras, mais faltas:** com 4 molduras o FIFO comete **mais** faltas (10) do que com 3 (9). O FIFO escolhe a vítima
  pela **ordem de carga**, sem olhar o uso: com 4 molduras, as páginas 1 e 2 — que voltam a ser usadas logo — são
  expulsas justamente antes de serem necessárias. Algoritmos que consideram o uso (como o LRU) evitam esse problema.
- **Com 5 molduras** todas as 5 páginas distintas cabem: só ocorrem as 5 faltas obrigatórias (a primeira carga de
  cada página) e nenhuma substituição. Mais molduras a partir daí não ajudam (6 = 5).
- **Custo no tempo:** cada falta bloqueia a thread por 5 unidades e exige uma nova troca de contexto
  (tempo total = 1 de CPU + faltas × 5 + trocas). Com 1–2 molduras o processo passa 81% do tempo com a CPU ociosa,
  esperando páginas — é o comportamento de *thrashing* em escala pequena.
