# Sprint 42 — Db2 e Informix: reestimativa (21/12/2026)

Estado: **Db2 feito; Informix Reservado (ADR-MDA-041)**. Antes: Reservada, desbloqueada em termos de decisão (ADR-MDA-002 e ADR-MDA-004 aprovados; PoC do host auxiliar executada, ver `poc/POC-02-host-auxiliar/`). Antes ela era um conector comum, de uma sprint. Com o isolamento aprovado, ela vira **uma sprint dividida em quatro entregas sequenciais**, cada uma com seu PR, e as duas últimas só rodam depois de as duas primeiras estarem verdes. Tamanhos são relativos (P, M, G), sem prazo: a EFT §13 diz que o roadmap não é estimativa de duração.

## O que mudou em relação ao plano original

- **Entra:** o host auxiliar, o protocolo e o conector proxy, que não existiam. É infraestrutura nova, reutilizável por qualquer conector nativo futuro.
- **Entram:** um ADR de driver para Db2 e outro para Informix (regra da fase: cada driver novo entra com ADR proposto no mesmo PR), a aprovação de pacote e de licença, e a parte de empacotamento do host (ADR-MDA-007, ainda Proposto).
- **Não entra:** redistribuir o `clidriver` ou o SDK do Informix (ADR-MDA-002); o usuário os instala.

## Entregas

| # | Entrega | Tamanho | Depende de | Pronto quando |
|---|---|---|---|---|
| 42.1 | **Host e protocolo** | G | ADR-004 | Projeto do executável do host (`MyDataAdministrator.ConnectorHost`) e biblioteca do protocolo (quadros, token, versões); `HostClient` com prazo por corrida e morte do host; regras da PoC (sem `Flush`, buffers explícitos, liberar a consulta antes do quadro final); proxy `IsolatedConnector` que implementa `IDatabaseConnector` por IPC (metadados, execução, streaming, cancelamento, esquema); testes de arquitetura do host (só contratos de conector). Provado com um conector de teste, **sem Db2**. |
| 42.2 | **Segurança e ciclo de vida do host** | M | 42.1 | Segredo só pelo canal; cofre e Security Engine no pai; host inicia só do caminho fixo e confere hash (ADR-007); limite de sessões e de memória por host; encerramento ao fechar a sessão ou ao morrer o pai; erros tipados (`Dependency` quando o cliente nativo falta, com instruções); testes de queda, travamento, cancelamento, órfão e vazamento (os da PoC, agora sobre o código de produção) em Windows e Linux. |
| 42.3 | **Db2** | G | 42.2, ADR do driver Db2, aprovação de pacote e licença | ADR-MDA-040 (proposto no PR); `Connectors/Relational/Db2` (código que roda no host) com opção de provedor para o caminho do `clidriver`; metadados, execução, paginação, esquema, capacidades e `docs/connectors/db2.md`; dialeto `db2` do SQL Engine (SQL PL, terminador de bloco); suíte de contrato contra Db2 num workflow separado (imagem Db2 Community), `MDA_TEST_DB2`; repetir queda, cancelamento e LOBs com o driver real. |
| 42.4 | **Informix** | M | 42.3, ADR do driver Informix | ADR-MDA-041 (Informix Reservado: sem servidor nem cliente para validar); mesmo desenho do Db2 (reaproveita o host), dialeto `informix` (SPL); contrato num workflow separado; se não houver imagem de teste utilizável ou o provedor .NET não servir, a entrega fica Reservada com o motivo registrado, sem forçar. |
| 42.5 | **Encerramento** | P | 42.3 e 42.4 | Matriz de capacidades, README dos conectores, `Fase-6-aceite.md` e `CLAUDE.md`. |

## Riscos e pontos a decidir ao começar

1. **Licença e pacote do driver da IBM** (`Net.IBM.Data.Db2` ou o provedor equivalente): confirmar a licença e se o pacote é redistribuível antes de adicionar. Por regra, só entra com ADR e aviso ao responsável.
2. **O driver real pode se comportar diferente do DuckDB da PoC** em cancelamento e queda. A PoC não prova isso; 42.3 repete os critérios com o `clidriver`.
3. **Imagem de teste do Db2** é pesada e pede aceite de licença do contêiner; vai em workflow próprio e agendado, como o Oracle. O Informix pode não ter imagem utilizável no CI.
4. **Custo de empacotamento:** o host é um segundo executável; sem o ADR-MDA-007 aprovado e um pipeline de release, o conector só roda a partir do código-fonte. Isso não bloqueia 42.1 a 42.3, mas bloqueia entregar Db2 a um usuário final.
5. **Concorrência:** a PoC mediu um host; o limite de sessões simultâneas (um host por sessão) e a memória somada precisam de medida com vários.
6. **Informix:** o plano da fase excluiu o SDK nativo; 42.4 só prossegue se o provedor suportado permitir o desenho acima.

## Ordem sugerida

42.1 e 42.2 não dependem de nenhum driver da IBM e podem ser feitas já; 42.3 espera a revisão de pacote e licença; 42.4 e 42.5 vêm depois. Um PR por entrega, CI verde em Windows e Ubuntu antes da próxima, como no resto da fase.

## Andamento

- **42.1 e 42.2 feitas (21/12/2026)**, no mesmo PR: o desenho mudou para um **provedor ADO.NET remoto** (ADR-MDA-039): a biblioteca `Connector.Isolation` (protocolo, `RemoteDb*`, `HostServer`), o executável `MyDataAdministrator.ConnectorHost` (lista fixa de drivers, vazia até o 42.3) e 20 testes de integração contra um host real com SQLite (queda, host mudo, cancelamento, órfão, segredo, integridade, limites). O conector Db2 será um conector relacional comum que usa `RemoteDbConnection`.
- **42.3 feita (21/12/2026)**: conector `Connectors/Relational/Db2` (ADR-MDA-040), dialeto `db2`, o host carrega o `IBM.Data.Db2.dll` da pasta do usuário (opção `client_path`; nada da IBM é redistribuído nem entra como pacote), 12 testes unitários, matriz de capacidades e `docs/connectors/db2.md`. **Não foi executado contra um Db2 real.** Comparar e sincronizar esquema ficam `Não suportado` até haver servidor para validar o DDL; o contrato `Db2ConnectorContractTests` só roda com `MDA_TEST_DB2` e `MDA_TEST_DB2_CLIENT`.
- **42.4 Informix: Reservado** pelo ADR-MDA-041 (sem servidor nem cliente para validar catálogo, paginação e SPL).
- **42.5 encerramento feita**: matriz, `Fase-6-aceite.md` e `CLAUDE.md`. Pendências: empacotamento do host na publicação (ADR-MDA-007; hoje o Desktop copia o host para `connector-host/` no build) e o aceite manual do Db2 pelo responsável.
