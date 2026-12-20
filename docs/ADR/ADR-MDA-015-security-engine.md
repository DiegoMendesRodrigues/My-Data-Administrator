# ADR-MDA-015 — Security Engine: risco e confirmação de comandos

| Campo | Valor |
|---|---|
| Status | Proposto |
| Data | 2026-12-20 |
| Requisitos | RF-MDA-014, RNF-MDA-010, RN-MDA-002, RN-MDA-003, RN-MDA-010, CA-MDA-007 |
| Substitui | — |

## Contexto

Hoje o `ExecuteQueryUseCase` só bloqueia comando que não seja leitura em perfil somente leitura. Operações destrutivas passam sem aviso, e a pendência está anotada no código. Com edição, importação e administração chegando (Fase 4), toda escrita precisa de um caminho único de proteção. O Security Engine **previne acidentes**; a autorização final continua sendo do SGBD (CLAUDE.md). Não há parser (ADR-MDA-008 pendente): o alvo e a ausência de `WHERE` saem de heurística sobre os tokens do `SqlLexer`.

## Opções consideradas

1. **Confirmar sempre que não for leitura.** Simples, mas treina o usuário a clicar sem ler e atrapalha o uso em ambiente local.
2. **Tabela de decisão por ambiente e risco, com confirmação por token (escolhida).** Pede confirmação onde há risco real e deixa o ambiente de desenvolvimento fluir.
3. **Confirmação só na interface.** Rejeitada: outros caminhos (edição, importação, administração) chamariam o conector sem passar por ela.

## Decisão

Opção 2.

- **Análise (`Engines/Sql`):** `IStatementRiskAnalyzer` devolve o risco do texto: `Destructive` (`DROP`, `TRUNCATE`, `DELETE` e `UPDATE` sem `WHERE`, `ALTER ... DROP`), com o alvo quando o texto o mostra. Na dúvida (texto incompleto, leituras divergentes do backslash) a classificação já é `Unknown`.
- **Decisão (`Engines/Security`):** `IRiskEvaluator` combina intenção, risco, ambiente e modo somente leitura:

| Caso | Produção | Demais ambientes |
|---|---|---|
| Leitura | permitir | permitir |
| Não leitura em perfil somente leitura | bloquear | bloquear |
| Destrutivo | confirmar | confirmar |
| Escrita, alteração de esquema, administrativo, desconhecido | confirmar | permitir |

- **Confirmação:** o caso de uso devolve o resumo com o código `query.confirmation_required` e um `ConfirmationRequestDto` (alvo, intenção, se é destrutivo, se é produção e token). Há um único nível de confirmação, um diálogo que mostra alvo, intenção e ambiente, sem digitar o alvo (decisão do responsável pelo produto). A interface reenvia o mesmo pedido com o token. O token é de uso único, vale 2 minutos e fica ligado à sessão e ao hash do texto: texto diferente invalida o pedido.
- **Um só caminho:** edição, importação e administração (Sprints 19 a 21) executam pelo `ExecuteQueryUseCase` ou por um núcleo extraído dele; nenhuma chama o conector sem passar pela avaliação.
- **Limite honesto:** SQL dinâmico dentro de strings ou procedimentos não é visto. O texto da interface não promete proteção total.

## Consequências

- Positivas: um ponto único de política; produção pede mais que desenvolvimento; a decisão é testável por tabela.
- Negativas: falsos negativos possíveis sem parser, sobretudo no T-SQL (`;` opcional); mitigados por heurística conservadora e corpus de testes por dialeto.
- A tabela é uma proposta: confirmação reforçada em produção (digitar o alvo) é uma decisão do responsável pelo produto.

## Validação

Testes da tabela de decisão (ambiente × intenção × somente leitura), corpus de `DELETE`/`UPDATE` sem `WHERE` e de `DROP` por dialeto, token (uso único, prazo, texto diferente) e fumaça da interface. Rever quando o ADR-MDA-008 (parser) for aprovado.
