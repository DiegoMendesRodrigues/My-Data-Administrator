# POC-02 — Host auxiliar de conector nativo (ADR-MDA-004)

PoC isolada da solution (próprios `Directory.Build.props` e `Directory.Packages.props`, sem lock files). Não faz parte do build nem do CI do produto; o workflow `poc-host.yml` a roda em Windows e Linux quando a pasta muda.

Valida o modelo do ADR-MDA-004: um processo auxiliar por sessão, falando com o aplicativo por um canal local privado, que carrega uma biblioteca nativa de terceiros. **A biblioteca nativa usada é o DuckDB** (`DuckDB.NET.Data.Full`), no papel do `clidriver` do Db2, que é proprietário e não está disponível aqui. Portanto a PoC prova o modelo de processo, não o comportamento do driver da IBM.

## Como rodar

```powershell
cd poc/POC-02-host-auxiliar
dotnet build -c Release
dotnet bin/Release/net10.0/Poc02.dll                 # todos os critérios
dotnet bin/Release/net10.0/Poc02.dll --only cancel   # um só: startup latency throughput kill crash hang cancel orphan secrets
```

## Desenho

- Um só executável com dois papéis: `--host <canal>` (auxiliar) e o modo normal (pai que roda os cenários).
- **Canal:** pipe nomeado (`CurrentUserOnly`, uma só instância, nome aleatório); no Linux o .NET o implementa como socket de domínio Unix. Quadros de `int32` com tamanho e tipo; cargas binárias (linhas em lotes de 2.000, sem materializar tudo).
- **Autenticação:** o pai gera um token de 256 bits e o entrega ao host **pelo stdin** (canal anônimo só dos dois); o primeiro quadro no pipe precisa carregá-lo, senão o host sai.
- **Segredo:** a senha só viaja no quadro `Open`, fica em memória no host e nunca é escrita em argumento, ambiente, arquivo, saída ou log.
- **Pai morre:** o stdin do host fecha e ele encerra sozinho.
- **Falhas:** todo erro vira um código tipado (`host.crashed`, `host.unresponsive`, `host.cancel_timeout`, `cancelled`, `driver`).

## Resultados

Windows 11 (24 núcleos, .NET 10.0.16) e Ubuntu (runner do GitHub, 4 núcleos), todos os critérios passaram nos dois.

| Medida | Windows | Linux |
|---|---|---|
| Partida do host (processo + canal + hello + open), mediana | 102 ms | 79 ms |
| Memória do host ocioso (working set) | 46 MiB | 81 MiB |
| Latência do canal (ping): p50 / p99 | 45 µs / 98 µs | 30 µs / 57 µs |
| 1 milhão de linhas × 3 colunas, no processo | 270 ms | 215 ms |
| O mesmo pelo host | 448 ms (x1,7) | 341 ms (x1,6) |
| Pico de memória do host nesse teste | 113 MiB | 148 MiB |
| Memória do pai (antes → depois) | 43 → 68 MiB | 65 → 117 MiB |
| Matar o host na consulta: reação do pai | 13 ms | 33 ms |
| Queda nativa (`FailFast`): erro no pai | `host.crashed`, host saiu com código ≠ 0 | idem (134) |
| Host travado: detectado e morto após o prazo de 2 s | 2,0 s | idem |
| Cancelar consulta longa (cooperativo) | 4 ms | 4 ms |
| Pai morre: host não fica órfão | sim | sim |
| Segredo em linha de comando, saída, ambiente, arquivos | não | não (inclusive `/proc/<pid>/environ`) |

## Achados que mudam a implementação

1. **`Flush` num pipe do Windows bloqueia** (vira `FlushFileBuffers` e espera o outro lado ler tudo): um host travado travaria o pai. Não se chama `Flush`.
2. **Buffer 0 (o padrão do servidor de pipe) faz toda escrita esperar o leitor.** O servidor precisa de buffers explícitos (aqui 256 KiB).
3. **A leitura e a escrita no canal não são canceláveis de forma confiável pelo token.** O prazo é uma corrida (`Task.WhenAny` com o relógio); vencido o prazo, o pai **mata o host**, o que quebra o canal e libera a leitura. Sem isso, uma consulta num host travado ficou presa por mais de 60 s mesmo com prazo de 2 s.
4. **O host precisa liberar a consulta antes do quadro final** (`Done`/`Error`), porque o pai pode enviar a próxima consulta assim que o recebe; do contrário a segunda recebe um erro de protocolo.
5. O custo do isolamento é o de serializar linhas: cerca de **1,6 a 1,7 vezes** o tempo de leitura direta, em 1 milhão de linhas pequenas, e 40 a 80 MiB de memória por host.

## Limites

- **Não** foi testado o `clidriver` do Db2 nem o SDK do Informix (proprietários; o usuário os instala, ADR-MDA-002). O comportamento de cancelamento e de queda desses drivers precisa ser conferido na Sprint 42, com a instalação do usuário.
- Linhas pequenas e tipos simples; sem LOBs, valores largos nem milhares de colunas.
- A medida de memória é o working set do sistema, sem separar a parte do driver.
- Sem concorrência de várias sessões ao mesmo tempo.
