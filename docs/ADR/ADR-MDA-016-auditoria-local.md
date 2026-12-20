# ADR-MDA-016 — Auditoria local de operações

| Campo | Valor |
|---|---|
| Status | Proposto |
| Data | 2026-12-20 |
| Requisitos | RF-MDA-014, RNF-MDA-003, RNF-MDA-008, EFT §27 item 5 (auditoria) |
| Substitui | — |

## Contexto

O ADR-MDA-006 definiu a retenção do histórico de SQL e deixou de fora a auditoria. O DADS §14.3 já prevê a tabela `audit_events`. A auditoria registra **o que foi feito**, não o que foi escrito: não pode virar um segundo histórico de SQL nem guardar dados.

## Opções consideradas

1. **Sem auditoria até a Fase 8.** Deixa as operações de escrita sem rastro local.
2. **Auditoria local de operações que mudam algo, sem texto nem valores (escolhida).**
3. **Auditoria com o texto do comando.** Rejeitada: repete o risco de credenciais no histórico, que o ADR-006 trata com cuidado.

## Decisão

Opção 2.

- **O que entra:** execuções que não são leitura (escrita, esquema, administrativas e desconhecidas), as bloqueadas por modo somente leitura e as confirmadas. Leitura pura não é auditada.
- **O que se grava:** identificador, conexão (vira `NULL` ao excluí-la), operação (`query.execute`), alvo quando conhecido, desfecho (`Succeeded`, `Failed`, `Cancelled`, `Blocked`), data em UTC, identificador de correlação (a operação) e um JSON de detalhes com conector, ambiente, intenção, risco, decisão, confirmação, hash SHA-256 do texto e código de erro. **Nunca texto SQL, parâmetros, valores nem resultados.**
- **Tabela:** `audit_events`, exatamente como no DADS §14.3 (`details_json` carrega os detalhes).
- **Falha de gravação:** nunca muda o resultado da operação; vai para o log como aviso, sem texto.
- **Retenção (em `preferences`):** ligada por padrão, 7 dias e 50.000 eventos, aplicada em segundo plano na inicialização e a cada 50 inserções. Ajuste na interface fica para uma sprint futura; até lá valem os padrões.

## Consequências

- Positivas: rastro local de quem mudou o quê, sem expor dados; reaproveita o padrão do histórico.
- Negativas: sem texto, a auditoria não diz o comando exato (só o hash, que casa com o histórico quando este guarda o texto).
- Os padrões (ligada, 7 dias, 50.000) seguem a decisão do responsável pelo produto sobre a retenção; o teto de entradas segue proposto.

## Validação

Testes de unidade (falha da auditoria não muda o resultado, leitura não é auditada, nenhum texto no registro), de integração (migration, `ON DELETE SET NULL`, retenção por idade e por quantidade) e revisão de que nenhum log ou registro contém SQL.
