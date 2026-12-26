# ADR-MDA-074 — Busca de objetos e de texto no banco inteiro

| Campo | Valor |
|---|---|
| Status | **Aprovado** pelo responsável pelo produto em 25/12/2026. Implementado nas Sprints 73 e 74 (25/12/2026); o que foi conferido está em `docs/connectors/README.md`. |
| Data | 2026-12-25 |
| Requisitos | RF-MDA-016, RF-MDA-010, RF-MDA-030, RN-MDA-009 |
| Substitui | — |

## Contexto

A busca atual vale para um nível da árvore (`MetadataQuery.SearchText`) ou para os nós já carregados. Falta achar uma coluna sem saber a tabela, ou um texto sem saber onde está. Ler o banco inteiro pode pesar no servidor, e um resultado parcial não pode parecer completo.

## Opções consideradas

1. **Consultas no próprio servidor**, de catálogo para objetos e `LIKE` por tabela para dados — sem cópia local e sempre atual; lento em tabelas grandes sem índice.
2. **Índice local** — rápido depois de pronto, mas grava dados do usuário no disco e envelhece.
3. **Percorrer os metadados pela árvore** — sem SQL novo, mas exige uma chamada por nó e não vê o corpo das rotinas.
4. **Busca textual nativa de cada banco** — rápida, mas depende de índices que o usuário raramente tem.

## Decisão

Opção 1, numa página "Buscar no banco" com duas abas.

**Objetos**

- Porta nova `IDatabaseConnector.ObjectSearch` (`IObjectSearchProvider`), membro com padrão `null`, no desenho de `Monitoring` e `Catalog`: sem chave em `CapabilityKeys`, e a tabela por conector vai para `docs/connectors/README.md`.
- Cada dialeto gera uma consulta de catálogo, com o termo como parâmetro: tabela, coluna, view, rotina, índice e gatilho. O texto das definições só é pesquisado se pedido.
- Duplo clique localiza o objeto no explorador.

**Dados**

- `IDataBrowseProvider.BuildSearchCommand`, com implementação padrão "não suportado": um `SELECT` por tabela, com `OR` entre as colunas pesquisadas, valor em parâmetro e curingas escapados como no filtro da grade.
- `SearchDataUseCase` percorre as tabelas uma a uma. Só colunas de texto por padrão; números, datas e UUID são opcionais e comparados como texto.
- Limites iniciais: 100 achados por tabela, 1.000 no total e 30 s por tabela.
- O resultado traz tabela, coluna, chave e trecho. Duplo clique abre a tabela filtrada.
- Maiúsculas e acentos seguem o banco; a página diz isso.

**Sessão.** A busca abre uma sessão própria no mesmo banco (ADR-072), para não prender o editor. Ela conta no limite de 8 por conexão e é fechada no fim. Em bancos `:memory:`, outra sessão veria outro banco: usa a atual.

**Não relacionais.** MongoDB pesquisa por expressão regular, com o termo escapado, nos campos vistos na amostra, e avisa que outros campos podem ter ficado de fora. Os demais ficam só com objetos, quando houver catálogo.

## Interface e reaproveitamento

Valem as [regras de interface e código](../plano/Fase-11-ferramentas-de-dados.md#regras-de-interface-e-código) da Fase 11. Aqui:

- **Menu.** Novo "Buscar no banco..." em Ferramentas, no menu da conexão e no do banco, com o ícone existente `Search`. Entrada `searchDatabase` no `ShortcutRegistry`, sem tecla padrão.
- **Tela.** Página da área central, e não janela, para continuar aberta enquanto se navega pelos achados: `NoticeBox`, campos e resultado, como `QueriesView`.
- **Progresso.** Objetos: indeterminada. Dados: tabelas pesquisadas de N, com o nome da atual. Os achados aparecem durante a busca. Cancelar mantém o que já foi achado, marcado como parcial.
- **Resultado.** "Completa" com ícone de sucesso; parcial, por corte, falha ou cancelamento, com ícone de aviso e a lista "não pesquisadas". Nenhum achado é informação, não erro.
- **Reaproveitar.** Curingas escapados do `RelationalBrowseBuilder`, filtro da grade ao abrir a tabela, `ActivateOwner` do explorador, `Pager`. A busca por nível (`MetadataQuery.SearchText`) continua como está.
- **Cuidado.** O termo é sempre parâmetro; os nomes vêm do catálogo e são citados pelo dialeto.

## Segurança

- Só leitura: todo texto gerado passa pelo classificador, e perfil somente leitura pode buscar.
- Antes da busca em dados, a página mostra o número de tabelas e a estimativa de linhas, se o catálogo a tiver, e pede para iniciar. Em Produção avisa da carga.
- Termo e trechos ficam na memória da página. Não vão para histórico, log, auditoria nem IA; as portas novas entram nas proibições de `AiRuleTests`.

## Consequências

- Em tabelas grandes a busca lê a tabela inteira; os limites reduzem o tempo de espera, não a carga já feita.
- Tabela com falha, sem permissão ou com tempo esgotado aparece em "não pesquisadas", com o motivo. O resumo só diz "completo" se não houver nenhuma nem corte por limite.
- Conector novo precisa declarar se tem busca de objetos.

## Fora do escopo

Índice local, substituir texto, conteúdo binário, expressão regular nos relacionais e busca em várias conexões.

## Validação

- **PoC:** custo da busca em definições no PostgreSQL e no SQL Server; cancelamento durante um `LIKE` longo em cada driver.
- **Pronto quando** um texto e uma coluna plantados são achados em cada SGBD do CI, `%`, `_` e `[` valem como literais, uma tabela sem permissão aparece como não pesquisada e o cancelamento responde em segundos.
