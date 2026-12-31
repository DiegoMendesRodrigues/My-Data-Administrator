# My Data Administrator

> Open-source desktop database administration, SQL development and data exploration for Windows and Linux.

Plataforma desktop gratuita e de código aberto para administrar, desenvolver, explorar e analisar bancos de dados relacionais, de documentos, chave-valor, distribuídos, embutidos e serviços de dados em nuvem, numa interface única.

**Versão 0.9.0.** Instaladores para Windows e Linux na [página de versões](https://github.com/DiegoMendesRodrigues/My-Data-Administrator/releases/latest); veja o [INSTALL.md](INSTALL.md). As fases 1 a 15 estão concluídas no código. O aceite manual foi concluído só para a modelagem (Fase 5); os demais estão pendentes ou parciais.

## Princípios

- **Desktop-first:** roda localmente, sem servidor central nem conta obrigatória.
- **Conectores oficiais:** mantidos pelo próprio projeto, com drivers oficiais ou maduros; sem marketplace de plugins.
- **Capacidades explícitas:** cada conector declara o que suporta, suporta em parte ou não suporta.
- **Segurança por padrão:** senhas no cofre do sistema operacional, TLS validado, logs sem segredos e operações destrutivas protegidas.
- **IA opcional e supervisionada:** sugestões passam por revisão; a IA nunca executa comandos sozinha.

## Funcionalidades

A interface e o manual do usuário estão em português (Brasil e Portugal), inglês, espanhol, alemão e francês. Nem todo recurso existe em todo banco: cada conector declara o que suporta (veja a [matriz de capacidades](docs/connectors/README.md)), e o que não está disponível aparece desabilitado, escondido ou com o motivo.

### Bancos de dados

| Tipo | Bancos | O que dá para fazer |
|---|---|---|
| Relacionais e embutidos | SQLite, DuckDB (arquivo, memória ou servidor), PostgreSQL, SQL Server, MySQL, MariaDB, Oracle, Firebird, IBM Db2 | Consultar, explorar, editar, importar, exportar, administrar e modelar |
| Genérico | ODBC (fonte de dados ou driver instalado) | Consultar, explorar tabelas e views, abrir dados e exportar; sem edição |
| Serviços gerenciados | Amazon Aurora (PostgreSQL, MySQL, DSQL), Google Cloud SQL (PostgreSQL, MySQL, SQL Server), AlloyDB, Azure SQL Database, Azure SQL Managed Instance, SingleStore | O mesmo do banco de origem, com os limites do serviço |
| Documentos | MongoDB, FerretDB, CouchDB, Couchbase, Azure Cosmos DB (NoSQL) | Editor somente leitura; documentos, contêineres e índices são alterados em janelas próprias |
| Chave-valor e distribuídos | Redis, Valkey, Amazon DynamoDB, Cassandra | Editor somente leitura; chaves, itens e estruturas são alterados em janelas próprias |

### Conexões

- Assistente em dois passos; criar, editar, renomear, duplicar, excluir e testar (o teste não grava nada).
- Grupos com arrastar e soltar, filtros de grupos e de conexões no painel.
- Ambiente (local, desenvolvimento, teste, homologação, produção, nuvem) identificado por cor, e opção de somente leitura.
- Senhas no cofre do sistema (Gerenciador de Credenciais do Windows ou Secret Service no Linux).
- Modo SSL, certificados de autoridade, de servidor e de cliente.
- **Túnel SSH** (senha ou chave privada, com conferência da impressão digital) e **proxy SOCKS5**.
- Identidade da nuvem (AWS IAM, Microsoft Entra ID, Google IAM) nos serviços que aceitam.
- Sessões mantidas vivas e reabertas quando caem, sem repetir comandos.
- Criação de bancos novos em arquivo (SQLite e DuckDB), sem sobrescrever o que já existe.

### Explorador de objetos

- Árvore de grupos, conexões e objetos: tabelas, views, views materializadas, coleções, índices, sequências, funções, procedimentos, triggers, sinônimos, pacotes e tipos, conforme o banco; em cada tabela, colunas, chaves, chaves estrangeiras, índices e triggers.
- Bancos do servidor (PostgreSQL e SQL Server, cada banco com a própria sessão), pastas de informações do sistema e de administração e tarefas salvas, executadas só quando você pede.
- Menus por item: abrir dados, abrir o editor, gerar SQL (`SELECT`, `INSERT`, `UPDATE`, `DELETE`, `MERGE` e DDL), filtrar e atualizar.

### Administração de objetos

- Tela de criação e edição de tabela: colunas, chaves, chaves estrangeiras, índices e `CHECK`, com o DDL atualizado enquanto você preenche.
- Copiar e colar tabela (com ou sem os dados), renomear, esvaziar e excluir, sempre com o script à vista.
- Criar e excluir esquemas, views, índices, sequências e outros objetos; editar definições; criar bancos onde o banco permite.
- Usuários, papéis e privilégios, com o SQL mostrado antes de aplicar e a senha escondida.
- Vacuum de tabela e do banco (PostgreSQL, DuckDB e, só o banco, SQLite).

### Editor SQL

- Realce de sintaxe, várias abas, abrir, salvar, renomear, reverter, importar e exportar arquivos `.sql`, e rascunhos restaurados ao reabrir a sessão.
- Executar a instrução sob o cursor, a seleção ou o script inteiro, em um novo resultado se quiser, e cancelar.
- **Transação manual:** desligar o auto-commit, escolher o nível de isolamento, confirmar ou desfazer.
- Autocompletar (Ctrl+Espaço) com palavras do dialeto, tabelas e colunas.
- Modelos de código: abreviação + Tab escreve o comando (`sel`, `selw`, `cnt`, `grp`, `jn`, `lj`, `ins`, `upd`, `del`, `ct`); você cria os seus, desativa os prontos, importa e exporta.
- Formatar, maiúsculas e minúsculas, comentar, remover espaços, localizar e substituir (com expressões regulares) e gerar UUID.
- Vários cursores e seleção em coluna.
- Parâmetros `:nome` (valor enviado à parte) e variáveis `${nome}` (trecho de texto), pedidos numa janela antes de executar; nenhum valor é gravado.
- Histórico de SQL com filtro, retenção configurável e opção de não guardar o texto; o texto de comandos com senha nunca é gravado.

### Depurador PL/pgSQL (PostgreSQL)

- Executar funções e procedimentos passo a passo, com pontos de parada, variáveis e resultado.
- Tudo numa transação desfeita ao terminar, a menos que você confirme manter.

### Resultados e dados

- Visões em grade, texto, registro, gráfico e mapa.
- Paginação, ordenação no servidor, filtros personalizados, ocultar e fixar colunas.
- Edição de células e linhas: incluir, duplicar, excluir e colar um bloco de células, com lista de alterações pendentes.
- **Painel Valor:** texto, JSON e XML formatados, hexadecimal, imagem e "Salvar valor como..."; substituir o conteúdo de um binário por um arquivo.
- **Agrupar e calcular:** contagem, distintos, nulos, soma, média, mínimo e máximo sobre as linhas carregadas, a tabela ou a consulta inteira.
- **Gráficos** de barras, linhas, dispersão e pizza, com a tabela dos números e PNG.
- **Mapa** offline para colunas espaciais ou latitude e longitude.
- Exportar para CSV, TSV, JSON, JSON Lines, XLSX e `INSERT`, com proteção contra fórmulas em planilhas.
- Importar CSV, TSV, JSON, JSONL e XLSX para uma tabela existente ou nova, com mapeamento, prévia e relatório do que foi recusado.

### Ferramentas de dados

- **Transferir** uma tabela, ou várias de uma vez, criando no destino as que faltam, com plano de soluções, prévia do DDL e relatório.
- **Comparar e sincronizar dados** entre duas tabelas, num só sentido, com confirmação.
- **Buscar no banco:** objetos pelo nome (e, se pedido, pela definição) e texto nas linhas.
- **Gerar dados fictícios** com quantidade e semente, respeitando tipos e chaves estrangeiras.

O alcance por banco está em [Ferramentas de dados](docs/connectors/README.md#ferramentas-de-dados-fase-11).

### Bancos não relacionais

- Consultas no formato de cada banco: comando JSON (MongoDB, FerretDB, CouchDB, Redis, Valkey), CQL, SQL++, PartiQL ou SQL da API NoSQL; o editor só lê.
- Criar, editar, duplicar e excluir documentos, um por vez; se o item mudou desde a leitura, nada é gravado.
- Redis e Valkey: texto, hash, lista, conjunto, conjunto ordenado e stream, expiração, renomear sem sobrescrever e esvaziar banco lógico.
- Bancos, coleções, keyspaces, tabelas, containers, índices, views e validadores, conforme o banco.
- Usuários e permissões no MongoDB, FerretDB, Redis, Valkey, CouchDB, Couchbase e Cassandra.

### Modelagem

- Engenharia reversa do esquema, salva em arquivo `.mdamodel.json` sem endereço nem senha.
- Diagrama ER com zoom, arraste e tela cheia, exportado para SVG, PDF e PNG.
- Gerar DDL, inclusive convertendo para outro banco, com indicação do que não tem equivalente.
- Comparar estruturas, gerar o script, aplicar com confirmação e consultar o histórico.
- Copiar os dados de um banco inteiro para as tabelas de outro.
- Dicionário de dados em Markdown ou HTML, sem IA.

### Monitoramento e backup

- Sessões e bloqueios, com árvore de quem bloqueia quem, atualização automática e encerramento de sessão.
- Métricas com gráficos e histórico local de 7 dias.
- Consultas mais caras, apontamentos de índices e plano de execução em árvore ou em caixas, com comparação entre dois planos e, para leituras confirmadas, "Executar e medir".
- Alertas locais sobre as métricas.
- Backup e restauração: comandos do próprio banco (SQL Server, SQLite, DuckDB) ou os programas dele (`pg_dump`, `mysqldump`, `mariadb-dump`, `gbak`, `mongodump`, `redis-cli`). No Windows, o aplicativo oferece baixar do fabricante o programa que faltar.

### Projetos, Git e GitHub

- **Projetos:** scripts, modelos e referências a conexões numa pasta sua, sem endereço nem senha no arquivo do projeto.
- **Favoritos e marcadores:** tabelas, views e coleções favoritas e linhas marcadas nos scripts, guardados neste computador.
- **Git** (2.34 ou mais novo): alterações, commit, histórico, branches, clone, buscar, receber, enviar e conflitos. A pasta é tratada como não confiável: configuração que executa programas desliga o Git do projeto, hooks não rodam e o que será publicado é verificado.
- **GitHub:** conta por token pessoal (no cofre) para listar, criar, renomear, mudar a visibilidade, arquivar e excluir repositórios, com confirmação, e clonar ou ligar um deles ao projeto.

### Segurança

- Confirmação para comandos de risco (`DROP`, `TRUNCATE`, `DELETE` ou `UPDATE` sem `WHERE`) e para escritas em produção.
- Perfil somente leitura bloqueia alterações.
- Auditoria local das operações que alteram dados, sem o texto dos comandos.
- Banco local do aplicativo cifrado, com a chave no cofre do sistema.
- Logs sem senhas. A proteção do aplicativo previne acidentes; a autorização final é sempre do banco.

### Inteligência artificial (opcional)

- Vem desligada. Gerar, explicar, corrigir, formatar e converter SQL, aconselhar consultas, revisar esquema, descrever tabelas e diagnosticar o servidor.
- Ollama e servidores locais compatíveis com OpenAI, ou Anthropic, OpenAI, DeepSeek, Gemini e Mistral.
- Você vê o texto exato antes do envio. Linhas de dados nunca são enviadas, e a IA nunca executa comandos. Detalhes em [docs/ai](docs/ai/README.md).

### Interface

- Manual do usuário dentro do aplicativo (F1), com sumário, busca e capturas, nos seis idiomas.
- Tema claro, escuro ou do sistema; pasta de dados à sua escolha.
- Menus, barras de ferramentas e de status, abas com histórico de navegação e tela cheia.
- Teclas de atalho configuráveis.
- **Ajuda > Verificar atualizações** diz se há uma versão nova, lendo a versão publicada no [website](https://mydataadministrator.aplicativoia.online); o aviso automático é opcional e vem desligado. Nada é baixado nem instalado.

### O que ainda não foi verificado

Boa parte dos bancos em servidor é testada em containers no CI ou só quando há um servidor configurado. Os provedores de IA, o GitHub, o SingleStore e o DuckDB em servidor nunca foram executados contra um serviço real. No Db2, só a suíte de contrato rodou, contra um container. O backup por programas do banco roda no CI do Ubuntu, mas não foi conferido no Windows nem com TLS. Leitores de tela, IME, tema escuro e Linux fazem parte dos [aceites manuais](docs/plano/) pendentes. Em projetos e Git, nada foi testado contra um servidor remoto real. Teste em um banco descartável antes de usar em produção.

## Plataformas

Windows 11 e as distribuições Debian, MX Linux, Ubuntu, Linux Mint, Pop!_OS, Zorin OS e Fedora.

## Tecnologia

.NET 10 (C#), Avalonia UI 12, MVVM, SQLite local, xUnit. Editor SQL: AvaloniaEdit.

## Instalar e compilar

O passo a passo para Windows e Linux, com dependências, publicação, atualização e remoção, está no [INSTALL.md](INSTALL.md). Para rodar a partir do código, com o [.NET SDK 10](https://dotnet.microsoft.com/download/dotnet/10.0):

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
| [INSTALL](INSTALL.md) | Instalação, compilação e publicação |
| [Manual do usuário](docs/manual/pt-BR/00-intro.md) | O mesmo manual que o aplicativo mostra com F1 |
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
