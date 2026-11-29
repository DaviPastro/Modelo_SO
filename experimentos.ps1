# Executa os 3 experimentos do relatório e salva cada saída em resultados/.
# Uso (na raiz do projeto):
#   powershell -ExecutionPolicy Bypass -File experimentos.ps1

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

$projeto = "src/OsSimulator.Cli"
$pasta = "resultados"
New-Item -ItemType Directory -Force -Path $pasta | Out-Null

Write-Host "Compilando..."
dotnet build $projeto -c Release --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw "Falha na compilação." }

# Roda o simulador com os argumentos informados e grava a saída em resultados/<nome>.txt
function Rodar([string]$nome, [string[]]$argumentos) {
    $saida = dotnet run --project $projeto -c Release --no-build -- @argumentos
    if ($LASTEXITCODE -ne 0) { throw "Falha ao executar $nome" }
    $saida | Out-File -FilePath "$pasta/$nome.txt" -Encoding utf8
    Write-Host "  ok  $nome"
}

Write-Host "Experimento 1: FCFS x RR x Prioridade nas 3 cargas"
foreach ($carga in "cpu", "es", "mista") {
    foreach ($algoritmo in "fcfs", "rr", "prioridade") {
        Rodar "exp1-$carga-$algoritmo" @("--carga", "workloads/carga-$carga.json", "--algoritmo", $algoritmo, "--quantum", "4")
    }
}

Write-Host "Experimento 2: quantum do Round Robin na carga mista"
foreach ($quantum in 1, 2, 4, 8, 16) {
    Rodar "exp2-mista-rr-q$quantum" @("--carga", "workloads/carga-mista.json", "--algoritmo", "rr", "--quantum", "$quantum")
}

Write-Host "Experimento 3: número de molduras (FIFO)"
foreach ($molduras in 1..6) {
    Rodar "exp3-belady-molduras$molduras" @("--carga", "workloads/memoria-belady.json", "--molduras", "$molduras")
}

# Junta só as linhas de métricas de todas as execuções em um arquivo
$resumo = foreach ($arquivo in Get-ChildItem "$pasta/exp*.txt" | Sort-Object Name) {
    "== $($arquivo.BaseName)"
    Get-Content $arquivo.FullName -Encoding UTF8 |
        Where-Object { $_ -match '^(Thread|T\d|Médias|Retorno por|CPU|Dispositivo|Memória|Arquivos|Trocas|Throughput)' }
    ""
}
$resumo | Out-File -FilePath "$pasta/resumo.txt" -Encoding utf8
Write-Host "Pronto. Resumo em $pasta/resumo.txt"
