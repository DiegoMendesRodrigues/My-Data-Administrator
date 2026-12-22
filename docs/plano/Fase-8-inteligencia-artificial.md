# Fase 8: Inteligência artificial (Sprints 51 a 57)

**Estado:** plano proposto em 22/12/2026, depois do encerramento da Fase 7. Os ADRs 048 a 052 abaixo ainda **não existem**; cada um é escrito e aprovado na sprint que o usa.

**Numeração:** esta é a Fase 8 do repositório e corresponde à fase 9 do roadmap da EFT §25 ("Inteligência artificial: provedores configuráveis, contexto consentido, proteção de dados e revisão humana"). A fase 10 da EFT (consolidação e lançamento) será a Fase 9 do repositório.

**Requisitos:** EFT §5.14 e §7, RF-MDA-062 a 065, CA-MDA-014, EAS §13.3 (Context Broker), RNF-MDA-003 e 004 (segredos), regras de segurança do `CLAUDE.md` ("a IA não recebe objetos de conexão nem executa comandos").

## Ponto de partida

- Segredos: `ISecretStore` com `SecretLease` já guarda senhas; a chave de API de um provedor segue o mesmo caminho (ADR-MDA-003), nunca SQLite, log ou arquivo.
- Fluxo de risco: `IConfirmationTokens`, Security Engine (`RiskEvaluator`), `AuditRecorder` e o padrão "prévia, token ligado ao hash, confirmação, auditoria sem texto" (ADR-015, 016, 020, 026, 046) servem de modelo.
- Contexto disponível: `SchemaSnapshot` (`IReadSchemaUseCase`), metadados do explorador, planos (`IQueryAnalysisUseCases`, Sprint 46), sessões e métricas (Fase 7). Nada disso inclui linhas de dados.
- `Engines/Ai` não existe; a EFT §10 já reserva o nome. HTTP puro (`HttpClient`) já foi usado em CouchDB e Couchbase sem pacote.
- Editor, SQL Engine (`IStatementClassifier`, `StatementRiskAnalyzer`) e histórico existem e são o único caminho para um SQL chegar ao banco.

## Sprints

| Sprint | Entrega | Pronto quando | Depende de |
|---|---|---|---|
| 51 | **Base e provedores locais.** Porta `IAiProvider` (`Application.Abstractions`: conversa com streaming e cancelamento, `ModelDescriptor` separando fabricante, provedor de acesso, modelo, endpoint, modalidades e capacidades), `Engines/Ai` (`AddMdaAi()`), tabela `ai_providers` (migration; sem chave de API), chave no cofre, **IA desligada por padrão** (RF-MDA-062), provedor local **Ollama** e **API compatível com OpenAI em endereço local**, ambos por `HttpClient`; página "IA" (configurar, testar conexão, escolher modelo) | Conversa de teste com servidor local falso nos testes; sem provedor configurado nenhuma função de IA aparece | 47 |
| 52 | **Context Broker.** `IContextBroker` monta o contexto mínimo por **nível** (nenhum, estrutura de objetos escolhidos, estrutura + texto da consulta, estrutura + plano); **linhas de dados nunca entram**; mascaramento (literais do SQL trocados por marcadores, nomes opcionais), limite de tamanho, prévia obrigatória do que sai e consentimento **por provedor remoto** registrado com data (RF-MDA-063); auditoria `ai.send` com provedor, nível, contagem e hash, **sem conteúdo** | A prévia mostra exatamente o payload; recusar a prévia não envia nada; provedor local dispensa o aviso de rede mas mantém a prévia | 51 |
| 53 | **SQL Assistant.** Painel no editor: gerar, explicar, corrigir e formatar SQL; a resposta é **texto para revisão**, com botão "inserir na aba" que **não executa**; qualquer execução segue o fluxo normal (`ExecuteQueryUseCase`, classificador, confirmação por risco, auditoria) (RF-MDA-064, CA-MDA-014); bloco de código extraído da resposta passa pelo `StatementRiskAnalyzer` e recebe selo de risco antes de inserir | Teste prova que nenhum caminho da IA chama o executor; SQL destrutivo sugerido aparece com o aviso e só roda com a confirmação normal | 52 |
| 54 | **Provedores de nuvem.** Anthropic e OpenAI (Google fora, decisão de 22/12/2026) por HTTP, sem SDK (ADR com a escolha e o aviso de licença/termos); chave só no cofre; TLS validado; estimativa de tokens e de custo na prévia; tempo limite, cancelamento e limite de requisições por minuto; erro do provedor traduzido sem ecoar chave nem payload | Cada provedor com servidor falso nos testes; chave ausente dá erro `Dependency` com instrução | 52 |
| 55 | **Query Advisor, Schema e DBA Assistant.** O contexto vem dos casos de uso existentes: plano e consultas custosas (Sprint 46), esquema (Sprint 27), sessões e métricas (Sprints 44 e 45); explica planos, sugere índices e reescritas **como texto**, nunca como ação; resposta do DBA Assistant que cite encerrar sessão ou restaurar só **aponta** para a tela correspondente, sem botão de execução | Cada assistente declara qual contexto usa e o nível; teste de arquitetura impede a IA de referenciar executores | 53 |
| 56 | **Documentation e Migration Assistant.** Dicionário de dados a partir do `SchemaSnapshot` com descrições sugeridas pela IA (opcional) e exportação Markdown e HTML (RF-MDA-065); conversão de dialeto de uma consulta ou script, mostrada **ao lado da original** e validada pelo classificador do dialeto de destino, sem aplicar | Dicionário gerado sem IA também funciona (só metadados); conversão nunca roda sozinha | 53 |
| 57 | **Encerramento.** Matriz de provedores em `docs/ai/`, teste de injeção de prompt (comentários e nomes de objetos com instruções, que são **dados**), revisão de logs e auditoria (nada de prompt, resposta, chave ou endereço com credencial), `docs/plano/Fase-8-aceite.md`, `CLAUDE.md` | Aceite manual escrito; nenhum pacote sem ADR | todas |

Fora desta fase por decisão de escopo: **Data Quality Assistant** e **Modeling Assistant** (EFT §7.3), que dependem de amostras de dados ou de edição do diagrama; ficam para depois do aceite desta fase.

## Decisões de desenho propostas

1. **Opt-in e desligada.** Nenhuma chamada de rede de IA sem provedor configurado, consentimento do provedor e prévia do envio. Desligar a IA nas preferências apaga a lista de consentimentos.
2. **Dados de linhas nunca saem.** O Context Broker só aceita metadados, texto de consulta e plano. Resultado de consulta, valor de coluna e amostra não têm caminho para o broker (teste de arquitetura e teste de payload). Valores literais da consulta são mascarados por padrão.
3. **A IA devolve texto.** Nenhuma classe de `Engines/Ai` referencia `IQueryExecutor`, `IStreamingQueryExecutor`, `IDataEditProvider`, `IAdminActionProvider` ou o gerenciador de sessões; só recebe DTOs de contexto (teste de arquitetura). O objeto de conexão e o perfil nunca chegam à IA (regra do `CLAUDE.md`).
4. **Conteúdo do banco é dado, não instrução.** Nomes, comentários e valores vindos do servidor entram no prompt delimitados e marcados como dados; a resposta é sempre tratada como não confiável (classificador e selo de risco antes de qualquer inserção).
5. **Sem pacote de IA.** Provedores por `HttpClient` e `System.Text.Json`, como CouchDB e Couchbase. Qualquer SDK que se mostre necessário entra com ADR, versão em `Directory.Packages.props` e linha em `THIRD-PARTY-NOTICES.md`.
6. **Auditoria sem conteúdo.** `ai.send` guarda provedor, modelo, nível de contexto, tamanho e hash; nunca o prompt, a resposta ou nomes de objetos. Histórico de conversa é da sessão e **não é persistido** por padrão (preferência explícita, com retenção, em decisão da Sprint 53).
7. **Catálogo de modelos controlado.** Lista embutida e versionada de modelos conhecidos por provedor, mais campo livre para o nome do modelo (Ollama e compatíveis listam os instalados); atualização só por release, sem baixar catálogo da rede.
8. **ADRs novos:** 048 (porta de IA, provedores locais e consentimento), 049 (Context Broker, níveis e mascaramento), 050 (SQL Assistant: a IA devolve texto), 051 (provedores de nuvem por HTTP), 052 (assistentes e documentação). A Sprint 57 reúne a matriz.

## Riscos

1. **Vazamento de dados:** o maior risco. Mitigação: níveis, prévia obrigatória, consentimento por provedor, mascaramento, teste que falha se linha de dados chegar ao broker.
2. **Injeção de prompt por metadados:** um comentário de coluna pode pedir "execute DROP". Mitigação: a IA não executa; saída passa pelo classificador; teste na Sprint 57.
3. **SQL perigoso sugerido e inserido por hábito:** selo de risco, inserção sem execução e confirmação normal na execução.
4. **Custo e termos dos provedores:** estimativa na prévia, limites de taxa, e aviso de que termos e retenção são do provedor.
5. **Qualidade variável do modelo local:** a função não promete resultado; a interface diz o modelo usado e que a resposta pode estar errada.
6. **Segredo em log:** chaves de API passam pelo `SensitiveDataRedactor`; teste de log com a chave de teste.
7. **Dependência de serviços externos nos testes:** nenhum teste chama provedor real; servidores HTTP falsos e, opcional e condicionado a variável, um Ollama local.
8. **Escopo:** nove assistentes na EFT; a fase cobre seis e adia dois (qualidade de dados e modelagem), registrado como limitação.

## Fora do escopo

Execução automática ou agêntica de comandos, ajuste fino e treinamento de modelos com dados do usuário, telemetria, IA em segundo plano com o aplicativo fechado, envio de linhas ou amostras, e-mail e webhook; instaladores, assinatura e releases (Fase 9).

## Estimativa

Sete sprints. As maiores são a 52 (broker, prévia e testes de vazamento) e a 54 (dois provedores de nuvem). A estimativa **não** inclui o aceite manual: avaliar a qualidade das respostas, a clareza da prévia e o comportamento com um modelo local real exige uma pessoa e hardware.

## Decisões do responsável pelo produto (22/12/2026)

1. **Provedores de nuvem da Sprint 54: Anthropic e OpenAI** (o Google fica fora desta fase). A IA local (Sprint 51) continua sendo o caminho sem nuvem.
2. **Histórico de conversa: não persistir por padrão** (vale só na sessão; persistir seria preferência explícita com retenção, desenhada na Sprint 53).
3. **Nomes de objetos: literais sempre mascarados; nomes de objetos enviados, com opção de mascarar.**
