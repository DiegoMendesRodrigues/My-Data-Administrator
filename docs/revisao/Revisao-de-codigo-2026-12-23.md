# Revisão de código (23/12/2026)

Revisão feita pelo Claude Opus 5.6 sobre o `main` no merge `e98d1e3`, seguindo os nove passos pedidos pelo responsável. Cada passo diz o que foi analisado, o que foi encontrado, como foi resolvido e o que ficou em aberto.

## Resumo

| # | Passo | Resultado principal |
|---|---|---|
| 1 | Código sem uso | 609 linhas removidas (textos, propriedades de tela, campos e parâmetros) |
| 2 | Otimização | Retenções numa só rotina; gráfico e filtros sem trabalho repetido |
| 3 | Dependências | Nenhum pacote obsoleto ou vulnerável listado; dois pacotes atualizados |
| 4 | Segurança | Gravação com resultado desconhecido, fotografia da cópia, backup do DuckDB em servidor e TLS corrigidos |
| 5 | Testes | Casos novos para cada defeito corrigido e para casos de uso sem teste próprio |
| 6 | Desempenho | Dois programas ou objetos que ficavam presos corrigidos; cálculo quadrático do gráfico removido |
| 7 | Consistência | Confirmação de transação e execução de script unificadas |
| 8 | Dados e licenças | Nenhum segredo nem dado pessoal indevido encontrado; o uso das marcas dos bancos segue como risco |

Commits: `10031cc` (passo 1), `e29fd79` (4 e 7), `e532bdc` (2 e 3), `03e2526` (5 e 6) e o deste relatório.

## Alcance e limites

- O `main` tem 625 arquivos C# em `src/` e 176 em `tests/`. A leitura **não foi linha a linha em tudo**. As buscas automáticas cobriram o repositório inteiro. A leitura atenta foi do código crítico e de boa parte do que mudou desde a revisão de 22/12/2026 (51 commits, 392 arquivos). O restante contou com aquela revisão (`docs/reviews/2026-12-22-revisao-geral.md`).
- Exportação, importação, registro de log e cofres de segredos quase não mudaram desde então. Aqui só foi conferida a diferença.
- Só SQLite, DuckDB embutido e SQL Server LocalDB rodaram nesta máquina. PostgreSQL, MySQL, MariaDB e os outros servidores dependem do CI. Nenhum servidor do responsável foi acessado.
- O aplicativo não foi usado manualmente.
- É uma revisão feita por IA. Não substitui revisão humana nem auditoria de segurança.

## 1. Código sem uso

**Analisado:** um analisador temporário (Roslyn, fora do repositório) contou as referências de tipos e membros. Cada candidato foi conferido por busca em XAML, injeção de dependência, geradores de código, textos e testes.

**Resolvido:** 53 textos, cerca de 27 propriedades de tela e alguns campos e parâmetros removidos. Nenhuma migration foi tocada.

**Em aberto:**
- Campos de contrato preenchidos e nunca lidos (`Origin`, `Granularity`, `ProviderMessage`, `IsTransient`, entre outros). Solução possível: mostrar na tela ou remover junto com a especificação.
- Membros usados só por testes, quatro imagens do logotipo sem referência, `poc/` e as tabelas do agendamento removido. Foram mantidos de propósito.

## 2. Otimização

- As rotinas de retenção da inicialização eram cópias; agora são uma só (`Program.cs`).
- O gráfico de métricas recalculava mínimo e máximo a cada ponto. Agora calcula uma vez por desenho.
- O filtro do resultado interpretava o texto digitado em cada linha. Agora interpreta uma vez.

Não houve medição antes e depois: são ganhos de complexidade, não números medidos.

## 3. Dependências e APIs

**Analisado:** `dotnet list package` com `--deprecated`, `--vulnerable --include-transitive` e `--outdated`, e as supressões de API obsoleta.

**Resolvido:** Snappier 1.3.1 → 1.3.3 e AWSSDK.DSQL 4.1.101.1 → 4.1.102, com lock files e avisos de terceiros.

**Em aberto:**
- `MongoDB.Driver` 3.5.0 → 3.14.2: não atualizado, porque não havia servidor aqui para validar. Fazer num PR próprio, com o CI.
- `SharpCompress` 0.48.0 → 0.50.12: também não atualizado; validar junto com o MongoDB.
- Versões maiores: Extensions, EF e Sqlite 11; SqlClient 8; MySqlConnector 3; Npgsql 11. Uma por PR.
- Duas supressões de API obsoleta, justificadas no código: `DuckDbConnectionFactory` e `DesktopSmokeTests`.

## 4. Segurança

**Referência usada:** o pedido cita "OWASP Top 30", que não existe. Foram usados o OWASP Top 10, o OWASP API Security Top 10 e os itens do ASVS que se aplicam a um aplicativo desktop.

### Corrigido

| Problema | Correção |
|---|---|
| Se a conexão caía durante o `COMMIT`, a tela podia dizer que tudo fora desfeito, quando o banco podia ter gravado | Novo resultado `transaction.commit_unknown`, que manda conferir o destino; nada é repetido sozinho. Vale para edição, importação, transferência, cópia e script de estrutura |
| A cópia de banco pedia um nível de isolamento com nome inválido, então podia ler tabelas de momentos diferentes | Cada conector declara o nível de fotografia; os testes de contrato conferem em servidor real, no CI |
| A mesma conexão podia ser origem e destino da cópia em duas sessões | Recusado (`transfer.same_session`) |
| O `DELETE` de "Substituir os dados" usava o tempo limite curto e a confirmação não dizia que era destrutivo | Tempo limite longo e aviso de operação destrutiva |
| No DuckDB em servidor, o backup tratava o caminho como se fosse da máquina do usuário | O caminho agora é tratado como do servidor |
| Uma falha de backup podia ir para a auditoria sem o resultado certo | Auditada como falha, com o código |
| O aviso de modo SSL sem validação não aparecia no modo padrão, que também não valida | O aviso aparece em todo modo que não valida |
| Com CA própria, um certificado emitido só para cliente podia identificar um servidor | Agora exige uso de servidor |
| O certificado de cliente lido só para conferência ficava aberto (no Windows, com a chave em arquivo temporário) | Descartado logo depois |
| O arquivo de segredo de um programa externo podia ficar pela metade no disco | Apagado em qualquer falha; pasta restrita ao usuário no Linux |

### Conferido por leitura, sem falha encontrada

- O token de confirmação é de uso único e fica ligado à sessão e ao conteúdo.
- Somente leitura bloqueia cópia, transferência, backup, sincronização e desenho de tabelas.
- A reconexão relê o segredo e mantém o modo somente leitura.
- A senha nunca vai em argumento de programa externo.
- Os downloads têm endereço, tamanho e hash fixos, e só redirecionam para HTTPS.
- A extração recusa caminhos fora da pasta.
- Os workflows têm permissão só de leitura por padrão e ações fixadas por commit.

### Em aberto

- **DuckDB em servidor:** sem "Exigir TLS", a conexão aceita ficar sem cifra. Não há aba SSL nem reconexão, e o somente leitura é garantido só pelo aplicativo. Solução: aba SSL como a do PostgreSQL e um usuário sem permissão de escrita no servidor.
- **Teste de conexão editada:** sem digitar a senha, a senha guardada é enviada ao endereço que estiver no formulário. A ação é do usuário. Solução: pedir a senha de novo quando o endereço mudar.
- **Mesmo banco por dois perfis diferentes:** a cópia não percebe. A troca é feita em transação. Solução: comparar um identificador do servidor.
- **Pacote do MySQL:** o fabricante só publica MD5. O endereço HTTPS e o tamanho também são fixos.
- **CA própria:** a revogação não é consultada.
- Banco local sem cifra (ADR-MDA-053) e `host.sha256` ao lado do executável: já registrados em 22/12.

## 5. Testes

**Analisado:** cerca de 1.300 métodos de teste. Foram procurados testes sem verificação, esperas fixas e casos de uso nunca citados; a leitura foi por amostra.

**Resolvido:**
- Queda no `COMMIT`, cancelamento, mesma sessão, fotografia da origem e backup em servidor.
- Programa externo com arquivo ilegível.
- Desenho de tabelas: token de outra tabela, reuso, somente leitura e script com duas instruções. Antes, só os testes de interface passavam por ali.
- Atalhos inválidos ou danificados, troca de grupo, certificados e filtros com números de 16 dígitos.

**Em aberto:**
- `ListConnectorsUseCase` só é exercitado por testes de interface.
- A remoção de caracteres inválidos no Word não tem teste próprio.
- Não há medição de cobertura.

## 6. Desempenho e complexidade

**Resolvido:**
- Um arquivo de backup ilegível deixava o programa externo esperando para sempre.
- A tabela copiada no painel mantinha na memória a sessão já fechada.
- O filtro do resultado comparava números grandes como `double` e confundia identificadores vizinhos.
- Um nome com caractere inválido em XML podia impedir o Word de abrir o relatório.

**Em aberto:** arquivos grandes, difíceis de manter: `CompareViewModel` (1.231 linhas), `SessionWorkspaceViewModel` (962), `TableDesignerViewModel` (861) e `TableBrowserViewModel.Editing` (850). Recomendação: separar a execução da cópia do `CompareViewModel` num PR próprio.

## 7. Consistência

**Resolvido:** a confirmação de transação virou `SessionTransactions`. Sincronização e desenho de tabelas usam a mesma execução (`SyncSupport.ApplyAsync`). A marca de parâmetro dos modelos de SQL deixou de ser duplicada. A lista de conectores com "RepeatableRead" virou uma propriedade do conector.

**Em aberto:** o começo de prévia e execução se repete em vários casos de uso, e a escolha de conexão se repete nas páginas.

## 8. Dados sensíveis e licenças

**Analisado:** busca por senhas, chaves, tokens, e-mails, endereços IP, nomes de servidor e caminhos pessoais em todos os arquivos versionados; licenças em `THIRD-PARTY-NOTICES.md`.

**Encontrado:** nada a corrigir. As senhas em testes são fictícias. Os servidores são de exemplo ou locais. O nome do responsável aparece só como autoria. A pasta `Apoio/` não é versionada, e o arquivo de credenciais não foi aberto; por isso os nomes reais de serviço não foram comparados um a um. O histórico do Git não foi varrido aqui: o CI faz isso com o gitleaks.

**Em aberto:**
- Os logotipos dos bancos são marcas dos donos, e algumas políticas pedem permissão. O uso foi decidido pelo responsável; a alternativa são ícones genéricos.
- Oracle, SNI do SQL Server e cliente IBM têm termos próprios, já tratados em ADRs.

## 9. Verificação final

| Verificação | Resultado |
|---|---|
| Compilação Debug e Release | 0 avisos, 0 erros |
| Testes em Debug, com LocalDB | 2.512 no total, 0 falhas, 426 pulados por falta de servidor |
| `dotnet restore --locked-mode` | sem erro |
| `dotnet format --verify-no-changes` | sem diferença |

**Não verificado:**
- O teste da fotografia da cópia, que só roda no CI.
- DuckDB em modo servidor real e TLS contra um servidor real.
- Backup por programa contra um banco real.
- Execução no Linux e uso manual das telas alteradas.
