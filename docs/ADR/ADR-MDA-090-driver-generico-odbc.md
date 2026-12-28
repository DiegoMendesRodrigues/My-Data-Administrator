# ADR-MDA-090 — Driver genérico por ODBC

| Campo | Valor |
|---|---|
| Status | **Aprovado** (27/12/2026; Fase 13); implementado nas Sprints 101 a 103 (28/12/2026), aceite manual pendente |
| Data | 2026-12-27 |
| Requisitos | EFT §4.3 e §21 (decisões abertas sobre JDBC e ODBC), RNF-MDA-005, 012 e 014, CA-MDA-009 e 015 |
| Substitui | — |

## Contexto

Só existem conectores oficiais; um banco fora do catálogo não conecta. O pedido citou JDBC/ODBC. Um driver genérico é código nativo de terceiros que não pode derrubar o aplicativo.

## Opções consideradas

1. **ODBC por `System.Data.Odbc`** (MIT): driver instalado pelo usuário; no Linux precisa do unixODBC; metadados limitados; sem modo de acesso somente leitura.
2. **JDBC por IKVM**: preso ao Java 8 e aumenta muito o pacote.
3. **JDBC por JVM auxiliar**: exige JRE, código Java no repositório e um protocolo novo.

## Decisão

Aprovada pelo responsável pelo produto em 27/12/2026:

- Opção 1, no `MyDataAdministrator.ConnectorHost` (ADR-004 e 039), em `Connectors/Relational/Odbc`.
- **JDBC rejeitado agora**, a rever se surgir um banco sem driver .NET nem ODBC.
- Perfil por DSN ou driver e atributos; `PWD`/`Password` recusados nas opções, senha injetada ao abrir; string de conexão fora dos logs.
- Dialeto de referência escolhido no perfil, padrão `ansi`.
- Capacidades: executar e exportar Completas (somente leitura **Parcial**, depende só do classificador); cancelar, transações, metadados e abrir dados Parciais; edição, esquema, administração, comparação, monitoramento e backup não suportados.
- O genérico não torna "suportado" nenhum banco excluído pela EFT §2.2.

## Detalhamento

| Camada | Mudança |
|---|---|
| Connectors/Relational/Odbc | projeto novo sobre `Relational.Common` e `Connectors/Isolation` |
| Hosts/ConnectorHost | provedor `odbc` na lista de permitidos |
| Engines/Sql | dialeto escolhido por perfil, não só por conector |
| Presentation | DSN ou driver e atributos; lista lida do registro (Windows) ou de `odbcinst.ini`/`odbc.ini` (Linux) |

Riscos: driver nativo que trava ou cai (o host é encerrado); no Linux sem unixODBC o conector aparece indisponível com o motivo.

## Regras obrigatórias de implementação

1. **Menus:** pode criar menu ou item quando for necessário, sempre com o ícone adequado (`Icons.axaml`; botões com `ButtonIcon.Name`) e, se tiver atalho ou item de menu, registro no `ShortcutRegistry`.
2. **Telas:** as mesmas práticas das outras telas das áreas internas (`PageViewModel`, `IUseCaseRunner`, bindings compilados, textos em pt-BR e inglês).
3. **Progresso:** toda operação com o banco ou com dados pedida pelo usuário mostra barra de progresso (`OperationViewModel` e `OperationPanel`), com etapa e, quando seguro, cancelar. Tarefas de fundo sem ação do usuário (ping, autocomplete) ficam de fora.
4. **Confirmação e falha:** visíveis para o usuário final e com ícone (`ConfirmationBox` para pedir confirmação; mensagens de sucesso e de falha com `ErrorTexts`); nunca só no log.
5. **Sem duplicar:** antes de criar uma ação ou classe, procurar o que já existe; reaproveitar ou extrair o comum, sem código redundante.
6. **Código seguro:** segredos só no cofre; nada sensível em log, auditoria ou IA; SQL com parâmetros e identificadores citados; processos sem shell; Security Engine, somente leitura e confirmação respeitados; entrada externa tratada como não confiável.

## Consequências

Atende o que o usuário tiver driver para atender, com menos recursos que um conector próprio. Segredos que o próprio DSN guarde ficam fora do nosso controle, e a tela avisa.

## Validação

Integração no CI Ubuntu com unixODBC e psqlODBC contra o PostgreSQL de teste (`MDA_TEST_ODBC`); contrato para o que for suportado; queda do driver no host. As coleções de `GetSchema` não foram verificadas.

## Decisões do responsável pelo produto

Em 27/12/2026 o responsável aprovou este ADR **com as recomendações** abaixo.

1. Aceitar ODBC e rejeitar JDBC: recomendação **sim**.
2. Bancos excluídos alcançados por ODBC: recomendação **permitir sem anunciar e sem suporte específico**.

## Complemento de 28/12/2026: o que foi implementado

- `System.Data.Odbc` 10.0.0, carregado só pelo host auxiliar; o manifesto `host.sha256` passou a cobrir o driver, o `deps.json` e o `runtimeconfig.json`. O protocolo do host é a versão 2 (ganhou a leitura de coleções de esquema).
- O endereço do perfil é `DSN=nome` ou `DRIVER=nome`; os atributos vão na opção `attributes` e o dialeto na opção `sql_dialect`, que só o conector `odbc` lê.
- Sem parâmetros `:nome`, porque o ODBC liga por posição.
- "Abrir dados" não usa cláusula de paginação: o executor descarta e corta as linhas.
- Não há a classe de contrato comum (`ConnectorContractTests`); o que é declarado é conferido por `DesktopCompositionTests.Odbc_RunsAndBrowsesThroughTheHelper` (`MDA_TEST_ODBC`) e pelos testes unitários. Cancelamento, queda do driver e exportação não têm teste próprio do ODBC.
