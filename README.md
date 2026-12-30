# My Data Administrator

> Open-source desktop database administration, SQL development and data exploration for Windows and Linux.

Plataforma desktop gratuita e de código aberto para administrar, desenvolver, explorar e analisar bancos de dados relacionais, de documentos, chave-valor, distribuídos, embutidos e serviços de dados em nuvem, numa interface única.

**Situação:** Fases 1 a 8, 10 (usuários e permissões), 11 (ferramentas de dados), 12 (projetos e Git) e 15 (conta do GitHub) concluídas no código (fundação, conectores, editor SQL, administração e dados, modelagem, conectores adicionais e nuvem, monitoramento, IA opcional, ferramentas, projetos, favoritos, marcadores e Git). O aceite manual foi concluído só para a modelagem (Fase 5); os demais estão pendentes ou parciais, inclusive o da [Fase 11](docs/plano/Fase-11-aceite.md). A Fase 9 (consolidação e lançamento) será executada depois da 11 e não começou. Ainda não há versão publicada.

## Princípios

- **Desktop-first:** roda localmente, sem servidor central nem conta obrigatória.
- **Conectores oficiais:** mantidos pelo próprio projeto, com drivers oficiais ou maduros; sem marketplace de plugins.
- **Capacidades explícitas:** cada conector declara o que suporta, suporta em parte ou não suporta.
- **Segurança por padrão:** senhas no cofre do sistema operacional, TLS validado, logs sem segredos e operações destrutivas protegidas.
- **IA opcional e supervisionada:** sugestões passam por revisão; a IA nunca executa comandos sozinha.

## Funcionalidades

A interface está em português (Brasil e Portugal), inglês, espanhol, alemão e francês. Nem todo recurso existe em todo banco: cada conector declara o que suporta (veja a [matriz de capacidades](docs/connectors/README.md)), e o que não está disponível aparece desabilitado ou com o motivo.

### Bancos de dados

| Tipo | Bancos | O que dá para fazer |
|---|---|---|
| Relacionais e embutidos | SQLite, DuckDB (arquivo ou servidor), PostgreSQL, SQL Server, MySQL, MariaDB, Oracle, Firebird, IBM Db2 | Consultar, editar, importar, exportar, administrar e modelar |
| Serviços gerenciados | Amazon Aurora (PostgreSQL, MySQL, DSQL), Google Cloud SQL (PostgreSQL, MySQL, SQL Server), AlloyDB, Azure SQL Database, Azure SQL Managed Instance, SingleStore | O mesmo dos relacionais, conforme o serviço |
| Documentos | MongoDB, FerretDB, CouchDB, Couchbase, Azure Cosmos DB (NoSQL) | Somente leitura no editor e na grade; no MongoDB, um documento por vez pode ser editado |
| Chave-valor e distribuídos | Redis, Valkey, Amazon DynamoDB, Cassandra | Somente leitura no editor e na grade; no Redis, uma chave por vez pode ser editada |

### Conexões

- Criar, editar, duplicar, excluir e testar (o teste não grava nada).
- Grupos, filtro por nome e escolha das conexões exibidas no painel.
- Ambiente (desenvolvimento, homologação, produção) identificado por cor e opção de somente leitura.
- Senhas no cofre do sistema (Windows Credential Manager ou Secret Service no Linux).
- Modo SSL e certificados por conexão; identidade da nuvem (AWS IAM, Microsoft Entra ID, Google IAM) nos serviços que aceitam.
- Sessões mantidas vivas e reabertas quando caem, sem repetir comandos.

### Explorador de objetos

- Árvore com tabelas, views, coleções, índices, sequências, funções, procedimentos e triggers; em cada tabela, colunas, chaves, chaves estrangeiras, índices e triggers.
- Bancos de dados do servidor (PostgreSQL e SQL Server, cada banco com a própria sessão), pastas de administração e de informações do sistema (conforme o banco) e tarefas salvas, executadas só quando você pede.
- Usuários, papéis e privilégios em PostgreSQL, SQL Server, MySQL, MariaDB e gerenciados compatíveis, com o SQL mostrado antes de aplicar.
- Menus por item: abrir dados, abrir o editor SQL, gerar SQL (inclusive MERGE), copiar e colar tabela, renomear, esvaziar, excluir, atualizar e filtrar.
- Tela de criação e edição de tabela (colunas, chaves, chaves estrangeiras, índices e `CHECK`), com o DDL atualizado enquanto você preenche.
- Vacuum de tabela e do banco (PostgreSQL, DuckDB e, só o banco, SQLite).

### Editor SQL

- Realce de sintaxe, várias abas, abrir, salvar, renomear, reverter, importar e exportar arquivos `.sql`, e rascunhos restaurados ao reabrir a sessão.
- Executar a instrução sob o cursor, a seleção ou o script inteiro, em um novo resultado se quiser, e cancelar.
- Autocompletar (Ctrl+Espaço) com palavras do dialeto, tabelas e colunas.
- Modelos de código: abreviação + Tab escreve o comando (`sel`, `selw`, `cnt`, `grp`, `jn`, `lj`, `ins`, `upd`, `del`, `ct`); você cria os seus, desativa os prontos, importa e exporta.
- Formatar, maiúsculas e minúsculas, comentar, remover espaços, localizar (Ctrl+F) e gerar UUID.
- Histórico de SQL com filtro, retenção configurável e opção de não guardar o texto; o texto de comandos com senha nunca é gravado.
- Vários cursores e seleção em coluna: próxima ocorrência (Ctrl+Shift+D), todas (Ctrl+Shift+L), Ctrl+Alt+clique e Alt+arrastar.
- Parâmetros `:nome` (valor enviado à parte) e variáveis `${nome}` (trecho de texto) nos scripts, pedidos numa janela antes de executar; nenhum valor é gravado.

### Resultados e dados

- Visões em grade, texto e registro, com painel de valor.
- Paginação, ordenação e filtros (inclusive personalizados), ocultar e fixar colunas.
- Edição de células e linhas: incluir, duplicar, excluir e colar um bloco de células; tudo passa por confirmação conforme o risco.
- Menu de contexto da célula: copiar, colar, filtrar, limpar filtros, ordenar, editar, atualizar e exportar.
- Exportar para CSV, TSV, JSON, JSONL, XLSX e `INSERT`.
- Importar CSV, TSV, JSON, JSONL e XLSX para uma tabela existente ou nova, com mapeamento, prévia e relatório do que foi recusado.
- Transferir uma tabela, ou várias de uma vez, criando no destino as que faltam, com plano de soluções, prévia do DDL e relatório.

### Ferramentas de dados

- **Buscar no banco:** objetos pelo nome (e, se pedido, pela definição) e texto nas linhas, no banco inteiro.
- **Agrupar, calcular e desenhar:** contagem, soma, média, mínimo, máximo e agrupamento, com gráfico de barras, linhas, dispersão ou pizza e PNG.
- **Comparar e sincronizar dados** entre duas tabelas, num só sentido, com confirmação.
- **Gerar dados fictícios** com quantidade e semente, respeitando tipos e chaves estrangeiras.
- **Painel Valor:** texto, JSON e XML formatados, hexadecimal, imagem e "Salvar como" (PDF e Office só podem ser salvos).
- **Mapa** offline para colunas espaciais (ou latitude e longitude).
- **Editar um documento do MongoDB ou uma chave do Redis**, com confirmação (FerretDB e Valkey não oferecem).

O alcance por banco está em [Ferramentas de dados](docs/connectors/README.md#ferramentas-de-dados-fase-11).

### Projetos e Git

- **Projetos:** scripts, modelos e referências a conexões numa pasta sua, sem endereço nem senha no arquivo do projeto. Scripts abrem e são editados mesmo sem conexão.
- **Favoritos e marcadores:** tabelas, views e coleções favoritas e linhas marcadas nos scripts, guardados neste computador.
- **Git:** usa o Git instalado (2.34 ou mais novo) para alterações, commit, histórico, branches, clone, buscar, receber, enviar e conflitos. A pasta é tratada como não confiável: configuração que executa programas desliga o Git do projeto, hooks do repositório não rodam e o que será publicado é verificado. Credenciais ficam com o Git e o SSH.
- **GitHub:** conecta uma conta com um token pessoal (no cofre do sistema) para listar, criar, renomear, mudar a visibilidade, arquivar e excluir repositórios, com confirmação, e clonar ou ligar um deles ao projeto. Ainda não foi testado contra o GitHub real ([roteiro](docs/plano/Fase-15-aceite.md)).

### Modelagem

- Engenharia reversa do esquema, salva em arquivo `.mdamodel.json`.
- Diagrama ER com zoom e arraste, exportado para SVG, PDF e PNG.
- Comparar esquemas, gerar o script, aplicar com confirmação e consultar o histórico das aplicações.
- Copiar os dados de um banco inteiro para tabelas vazias de outro.
- Dicionário de dados em Markdown ou HTML, sem IA.

### Monitoramento e administração

- Sessões e bloqueios do servidor, com árvore de quem bloqueia quem, atualização automática e encerramento de sessão.
- Métricas com gráficos e histórico local.
- Consultas mais caras, plano de execução (sem executar a instrução) e apontamentos de índices.
- Plano estimado em árvore, com a etapa mais cara e o texto original, na página Consultas e no editor SQL ("Explicar plano", Ctrl+Shift+P), em árvore ou em caixas e com comparação entre dois planos e, para leituras confirmadas, "Executar e medir" (linhas e tempo reais, com a transação desfeita; não no SQLite): PostgreSQL, SQL Server, MySQL, MariaDB, SQLite e DuckDB.
- Alertas locais sobre as métricas.
- Backup e restauração: comandos do próprio banco (SQL Server, SQLite, DuckDB) ou os programas dele (`pg_dump`, `mysqldump`, `mariadb-dump`, `gbak`, `mongodump`, `redis-cli`). No Windows, o aplicativo oferece baixar do fabricante o programa que faltar.

### Segurança

- Confirmação para comandos de risco (`DROP`, `TRUNCATE`, `DELETE` ou `UPDATE` sem `WHERE`) e para escritas em produção.
- Perfil somente leitura bloqueia alterações.
- Auditoria local das operações que alteram dados, sem o texto dos comandos.
- Logs sem senhas. A proteção do aplicativo previne acidentes; a autorização final é sempre do banco.

### Inteligência artificial (opcional)

- Vem desligada. Gerar, explicar, corrigir, formatar e converter SQL, aconselhar consultas, revisar esquema, descrever tabelas e diagnosticar o servidor.
- Ollama e servidores locais compatíveis com OpenAI, ou Anthropic, OpenAI, DeepSeek, Gemini e Mistral.
- Você vê o texto exato antes do envio. Linhas de dados nunca são enviadas, e a IA nunca executa comandos. Detalhes em [docs/ai](docs/ai/README.md).

### Interface

- Manual do usuário dentro do aplicativo (F1), com sumário, busca e capturas, nos seis idiomas.
- Tema claro, escuro ou do sistema; idioma com bandeira; pasta de dados à sua escolha.
- Menus, barras de ferramentas e de status, abas com histórico de navegação e tela cheia.
- Teclas de atalho configuráveis.

### O que ainda não foi verificado

Boa parte dos bancos em servidor é testada em containers no CI ou só quando há um servidor configurado. Os provedores de IA e o DuckDB em servidor nunca foram executados contra um serviço real. No Db2, só a suíte de contrato rodou, contra um container. O backup por programas do banco roda no CI do Ubuntu, mas não foi conferido no Windows nem com TLS. Nas ferramentas de dados, a busca, a compensação da transferência e o gerador não rodaram contra Oracle ou Firebird. Leitores de tela, IME, tema escuro e Linux nas telas novas fazem parte do aceite manual pendente. Em projetos e Git, nada foi testado contra um servidor remoto real (GitHub, GitLab, Bitbucket) nem no Linux ([roteiro](docs/plano/Fase-12-aceite.md)).

## Plataformas

Windows 11 e as distribuições Debian, MX Linux, Ubuntu, Linux Mint, Pop!_OS, Zorin OS e Fedora.

## Tecnologia

.NET 10 (C#), Avalonia UI 12, MVVM, SQLite local, xUnit. Editor SQL: AvaloniaEdit.

## Compilar

Requer o [.NET SDK 10](https://dotnet.microsoft.com/download/dotnet/10.0) (a versão está fixada em `global.json`).

```bash
dotnet restore MyDataAdministrator.sln
dotnet build MyDataAdministrator.sln -c Release
dotnet test --solution MyDataAdministrator.sln -c Release
dotnet run --project src/Desktop/Desktop
```

Os dados locais (banco SQLite e logs) ficam em `%LOCALAPPDATA%\MyDataAdministrator` no Windows e em `~/.local/share/MyDataAdministrator` no Linux; a pasta pode ser trocada nas Preferências, e a variável `MDA_DATA_DIR` vence sobre a escolha.

Os testes de contrato e integração de servidores usam um banco descartável e só rodam com a variável de ambiente correspondente (por exemplo `MDA_TEST_POSTGRES`, com uma string de conexão de administração); sem ela, são pulados. No CI, os servidores sobem em containers no job Ubuntu.

Senhas de conexão ficam no cofre do sistema: Windows Credential Manager ou, no Linux, o Secret Service (GNOME Keyring, KWallet, KeePassXC) acessado pelo `secret-tool`, do pacote `libsecret-tools` (ADR-MDA-003). Sem ele, conexões com senha não podem ser salvas.

## Documentação

| Documento | Conteúdo |
|---|---|
| [EFT](docs/EFT/) | Especificação Funcional e Técnica: requisitos, catálogo de bancos, roadmap |
| [EAS](docs/EAS/) | Especificação de Arquitetura de Software |
| [DADS](docs/DADS/) | Arquitetura Detalhada da Solução: projetos, contratos, testes, CI |
| [ADR](docs/ADR/) | Registros de decisões de arquitetura (editor SQL: ADR-MDA-001; histórico de SQL: ADR-MDA-006) |
| [POC-01](poc/POC-01-editor/) | Prova de conceito do editor SQL (AvaloniaEdit e CodeMirror 6), fora da solution |
| [Plano da Fase 2](docs/plano/Fase-2-conectores-prioritarios.md) | Sprints 5 a 10: conectores prioritários |
| [Plano da Fase 3](docs/plano/Fase-3-editor-sql.md) | Sprints 11 a 15: editor SQL profissional |
| [Plano da Fase 4](docs/plano/Fase-4-administracao-e-dados.md) | Sprints 16 a 21: administração e dados (Security Engine, grade, edição, importação e exportação) |
| [Planos das Fases 5 a 11 e aceites](docs/plano/) | Modelagem, conectores adicionais e nuvem, monitoramento, IA, usuários e permissões, [ferramentas de dados](docs/plano/Fase-11-ferramentas-de-dados.md), consolidação e lançamento |
| [Plano da Fase 12](docs/plano/Fase-12-projetos-e-git.md) e [aceite](docs/plano/Fase-12-aceite.md) | Projetos, favoritos, marcadores e Git |
| [Plano da Fase 15](docs/plano/Fase-15-contas-github.md) e [aceite](docs/plano/Fase-15-aceite.md) | Conta e repositórios do GitHub |
| [Interface](docs/ui/Interface-v1.md) | Menus, telas e atalhos |
| [Conectores](docs/connectors/) | Matriz de capacidades e comportamento de cada conector |

## Contribuir

Veja [CONTRIBUTING.md](CONTRIBUTING.md) e o [Código de Conduta](CODE_OF_CONDUCT.md). Vulnerabilidades: [SECURITY.md](SECURITY.md).

## Licença

[Apache License 2.0](LICENSE). Componentes de terceiros: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
