# ADR-MDA-006 — Retenção do histórico de SQL

| Campo | Valor |
|---|---|
| Status | Proposto |
| Data | 2026-12-19 |
| Requisitos | RF-MDA-025, RNF-MDA-003, RNF-MDA-004, RNF-MDA-013, CA-MDA-010 |
| Substitui | — |

## Contexto

O RF-MDA-025 (P1) exige manter o histórico de consultas executadas e a recuperação de sessões de edição. A EAS §12.3 prevê que o histórico pode ser "potencialmente alto" em volume, e a EAS §14 separa a preferência de guardar o SQL integral do log de aplicação (que nunca contém dados sensíveis). O DADS §14.3 define a tabela `query_history`, a exclusão e limpeza e um modo de privacidade reforçada (hash e metadados). Falta decidir a política: o que é gravado por padrão, por quanto tempo e como lidar com instruções que carregam credenciais. Hoje só existe a tabela `connection_profiles`; não há histórico, nem tabela de preferências.

Este ADR cobre só o histórico de SQL. A retenção de auditoria e de snapshots (EFT §27 item 5) será decidida com o Security Engine.

## Opções consideradas

1. **Ligado por padrão, com o texto completo**, retenção por idade e quantidade e modos configuráveis. Atende ao RF-MDA-025 (recuperar a consulta). Contra: o texto pode conter dados sensíveis (literais, credenciais).
2. **Só metadados e hash por padrão.** Mais privado, mas esvazia o requisito: não dá para recuperar a consulta.
3. **Desligado por padrão.** Contraria o "deve manter" de um requisito P1.

## Decisão

Opção 1. Regras:

- **Modos globais:** `Full` (padrão), `MetadataOnly` (grava hash SHA-256 e metadados, sem texto, equivalente ao modo de privacidade reforçada do DADS) e `Off` (nada é gravado).
- **Retenção padrão:** 90 dias **e** no máximo 10.000 entradas, o que ocorrer primeiro; ambos configuráveis. A limpeza roda na inicialização, depois das migrations, e a cada N inserções, fora da thread de UI.
- **Ações explícitas do usuário:** limpar tudo, limpar por conexão e excluir uma entrada.
- **Credenciais:** instruções que gerenciam credenciais são gravadas **sem o texto**, como no modo `MetadataOnly`, mesmo no modo `Full`. Exemplos: `PASSWORD`, `IDENTIFIED BY`, `CREATE`/`ALTER LOGIN|USER|ROLE`, `CREATE CREDENTIAL` e `CREATE SECRET` (DuckDB). O detector é por tokens e conservador: na dúvida, não grava o texto. Não reutiliza o `SensitiveDataRedactor` do log, que só reconhece `chave=valor` e não pega `PASSWORD 'x'`.
- **Tamanho:** texto acima de 256 KiB é truncado, com o indicador `text_truncated`; o hash é calculado sobre o texto completo.
- **O que entra:** toda execução, com resultado `Succeeded`, `Failed`, `Cancelled` ou `Blocked` (bloqueada pelo modo somente leitura). Nunca parâmetros, result sets nem senhas (DADS §14.3).
- **Falha ao gravar o histórico** não falha a consulta: vira log de aviso sanitizado.
- **Conexão excluída:** a chave estrangeira usa `ON DELETE SET NULL` (como no DADS) e a entrada guarda também `connector_id`, para continuar legível.
- **Recuperação de sessões de edição** (segunda metade do RF-MDA-025) segue os mesmos modos: em `Off`, rascunhos não são salvos automaticamente. A mecânica fica no plano da Fase 3.
- **Configuração:** o modo e os limites ficam numa tabela `preferences` chave-valor, criada na mesma migration do histórico (hoje não há tabela de preferências).

**Desvios do DDL do DADS §14.3:** `sql_text` passa a aceitar NULL; entram as colunas `sql_hash`, `text_truncated`, `connector_id` e `statement_count`. Datas em UTC (`DateTimeOffset`), com índice em `executed_at_utc`.

## Consequências

- O RF-MDA-025 deixa de ficar pendente e a política de privacidade é explícita e configurável. O usuário recupera consultas antigas; consultas com credenciais não ficam gravadas.
- Com `Full` por padrão, literais sensíveis em consultas comuns (por exemplo, dados pessoais num `WHERE`) ficam em texto no SQLite local. O risco é aceito por ser o dado do próprio usuário na própria máquina; o modo `MetadataOnly` e as ações de limpeza o mitigam, e a interface deve explicar isso.
- O detector de credenciais é conservador e pode deixar de gravar o texto de instruções inofensivas; isso é preferível ao vazamento.
- Código afetado na implementação (Fase 3): `ExecuteQueryUseCase`, nova porta `IQueryHistoryRepository` em `Application.Abstractions`, entidade, configuração e migration em `Infrastructure/Persistence.Sqlite`, e textos em `Presentation.Resources`.

## Validação

Testes, sem PoC:
- Unitários: limpeza por idade e por quantidade, detector de credenciais (incluindo variações de caixa, comentários e vários comandos no mesmo script), truncamento, modos `Full`/`MetadataOnly`/`Off`.
- Integração com SQLite: 100 mil linhas, medindo o custo de inserção e de limpeza.
- Teste de que a falha ao gravar o histórico não falha a consulta.

**Aprovação:** pendente. A aprovação dos números padrão (90 dias, 10.000 entradas, 256 KiB e `Full`) é do responsável pelo produto; o merge deste ADR a registra.
