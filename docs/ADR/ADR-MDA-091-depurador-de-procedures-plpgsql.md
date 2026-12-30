# ADR-MDA-091 — Depurador de procedures PL/pgSQL

| Campo | Valor |
|---|---|
| Status | **Aprovado** (27/12/2026; Fase 13); prova de conceito feita em 28/12/2026 com decisão de **seguir**; implementado em 28/12/2026 |
| Data | 2026-12-27 |
| Requisitos | Sem requisito na EFT (proposto: novo RF na EFT 1.5); RF-MDA-015, RNF-MDA-009 e 010 |
| Substitui | — |

## Contexto

É preciso depurar PL/pgSQL em qualquer servidor PostgreSQL. A extensão `pldebugger` exige `shared_preload_libraries` e, na prática, superusuário, e costuma faltar em serviços gerenciados.

## Opções consideradas

1. **Só `pldebugger`**: completo, mas indisponível em muitos servidores.
2. **Instrumentar uma cópia temporária da função**: só SQL comum, com escopo menor.
3. **Os dois**, escolhendo conforme o servidor.
4. Fronteiras de instrução por **scanner próprio** sobre o `SqlLexer` ou por `libpg_query` (BSD-3, biblioteca nativa sem binding .NET oficial).

## Decisão

Aprovada pelo responsável pelo produto em 27/12/2026:

- Opção 3: `pldebugger` quando instalado; senão, **modo por instrumentação**, identificado na tela.
- Porta `IDatabaseConnector.Debugger` (padrão `null`), só no PostgreSQL.
- Scanner próprio em `Engines/Sql`; `libpg_query` é o plano B se o scanner falhar no corpus da PoC.
- O alvo roda numa transação desfeita ao terminar, com opção explícita de confirmar. Executá-lo é `Administrative`: confirma em produção e é bloqueado em somente leitura.
- Valores de variáveis nunca vão para log, auditoria nem IA. Auditoria `debug.session`.

## Detalhamento

### Como funciona o modo por instrumentação

1. Dentro da transação de depuração, ler o corpo, os argumentos e as opções da função.
2. Criar em `pg_temp` uma cópia com uma sonda **na mesma linha** de cada instrução, para os números de linha de erros não mudarem. O servidor valida o corpo; inválido é recusado.
3. A sonda envia linha e variáveis por `RAISE NOTICE` e pede um advisory lock compartilhado da linha e do "passo".
4. Uma segunda sessão segura em modo exclusivo as linhas com ponto de parada (e a chave "passo" no passo a passo), e solta para continuar.
5. Na transação: `statement_timeout = 0`, `lock_timeout = 0`, `client_min_messages = notice`.
6. Ao terminar, tudo é desfeito.

Variáveis: DECLARE, parâmetros e variáveis de FOR, como `to_jsonb` limitado a 4 KiB; record não atribuído aparece como sem valor.

**Vazamento:** se `log_min_messages` estiver em `notice` ou mais detalhado, o servidor gravaria os valores no log dele; a sessão mostra só linhas e explica. O log do Npgsql não pode levar os avisos.

### Recusado, com o motivo na tela

`SECURITY DEFINER`; procedure com `COMMIT` ou `ROLLBACK`; função de trigger; linguagem que não seja `plpgsql`; réplica; falta do privilégio `TEMP`; Aurora DSQL e compatíveis não testados (`Unsupported`); corpo que o scanner não entenda com certeza.

### Avisado antes de executar (o desfazer não cobre)

`nextval`/`setval`, `dblink`, `postgres_fdw`, `pg_terminate_backend`, `pg_cancel_backend`, `COPY … TO PROGRAM` e bloqueios de sessão da própria função. Com `log_statement = ddl`, o corpo instrumentado vai para o log.

## Regras obrigatórias de implementação

1. **Menus:** pode criar menu ou item quando for necessário, sempre com o ícone adequado (`Icons.axaml`; botões com `ButtonIcon.Name`) e, se tiver atalho ou item de menu, registro no `ShortcutRegistry`.
2. **Telas:** as mesmas práticas das outras telas das áreas internas (`PageViewModel`, `IUseCaseRunner`, bindings compilados, textos em pt-BR e inglês).
3. **Progresso:** toda operação com o banco ou com dados pedida pelo usuário mostra barra de progresso (`OperationViewModel` e `OperationPanel`), com etapa e, quando seguro, cancelar. Tarefas de fundo sem ação do usuário (ping, autocomplete) ficam de fora.
4. **Confirmação e falha:** visíveis para o usuário final e com ícone (`ConfirmationBox` para pedir confirmação; mensagens de sucesso e de falha com `ErrorTexts`); nunca só no log.
5. **Sem duplicar:** antes de criar uma ação ou classe, procurar o que já existe; reaproveitar ou extrair o comum, sem código redundante.
6. **Código seguro:** segredos só no cofre; nada sensível em log, auditoria ou IA; SQL com parâmetros e identificadores citados; processos sem shell; Security Engine, somente leitura e confirmação respeitados; entrada externa tratada como não confiável.

## Consequências

O modo por instrumentação depura só a função de cima (não entra nas chamadas) e recusa o que não reproduz com fidelidade. Os bloqueios ficam presos enquanto a depuração está parada, e a tela avisa.

## Validação

PoC de um sprint, com decisão de seguir ou parar registrada aqui: aviso (`NOTICE`) chegando ao vivo no Npgsql durante um comando parado 30 s; pausa, passo, parada incluída ao vivo, abortar e queda de cada sessão; PostgreSQL 13 a 17 em container; serviços gerenciados se houver conta (privilégio `TEMP`, `log_min_messages`, tempos limite). O scanner não pode produzir instrumentação errada que o servidor aceite. **Nada disso foi verificado.**

## Decisões do responsável pelo produto

Em 27/12/2026 o responsável aprovou este ADR **com as recomendações** abaixo.

1. Aceitar o escopo reduzido do modo por instrumentação: recomendação **sim**.
2. Ocultar valores quando o log do servidor os gravaria: recomendação **sim**.
3. Scanner próprio: recomendação **sim**.
4. Criar o requisito na EFT.

## Resultado da prova de conceito (28/12/2026): seguir

Workflow `Debugger` (`tests/Integration/Integration.PostgreSql/DebuggerPoc`), PostgreSQL 13 a 17 em container: 9 testes de 9 em cada versão, nenhum pulado.

Verificado, no modo por instrumentação (funções marcadas à mão, sem scanner):

- o aviso chega enquanto o comando está parado há 30 s (com `CommandTimeout = 0`);
- ponto de parada em laço para em toda volta; passo a passo; ponto incluído com a função parada; pausa de uma função em execução; abortar não deixa alterações;
- a sonda, escrita como atribuição, não muda `FOUND` nem `ROW_COUNT`, e o número da linha de um erro é o mesmo da função original;
- se a sessão de controle cai, o alvo é interrompido com `query_canceled`, que `WHEN OTHERS` não captura; se a sessão alvo cai, nada fica.

No modo `pldebugger` (`pldbg_oid_debug` e `pldbg_attach_to_port`): parar, avançar um passo, ler variável e abortar.

O que a prova ensinou para as Sprints 105 e 106:

- cada porta tem **duas chaves usadas em alternância** (a contagem vem de sequências temporárias, que um bloco `EXCEPTION` não desfaz), para soltar a parada atual não liberar a seguinte;
- uma parada só vale quando `pg_locks` mostra o alvo esperando: o aviso pode ser de uma linha já passada;
- a variável da sonda precisa de um `DECLARE`, criado quando a função não tem.

Não verificado: o scanner, serviços gerenciados, `log_min_messages` e a ligação do `pldebugger` a partir do aplicativo com um usuário sem superusuário.

## Complemento da implementação (28/12/2026)

- O modo `pldebugger` é usado só quando o servidor carregou o plugin, a extensão existe no banco e o usuário é superusuário; nos outros casos, instrumentação.
- Nele, continuar é uma sequência de `pldbg_step_over`, comparando a linha com os pontos de parada: pausar e marcar pontos valem com a rotina rodando. Não entra nas rotinas chamadas e a tela não mostra pilha.
- O fim da chamada não responde à sessão de controle, então a espera dela é cancelada.
- As recusas do modo por instrumentação valem também para o `pldebugger`.
