# ADR-MDA-003 — Cofre de segredos: Windows Credential Manager e Secret Service

| Campo | Valor |
|---|---|
| Status | Proposto |
| Data | 2026-12-19 |
| Requisitos | RNF-MDA-003, RF-MDA-007, CA-MDA-001, CA-MDA-010 |
| Substitui | — |

## Contexto

Senhas, tokens e chaves de conexão não podem ficar em texto puro no SQLite local, em arquivos de configuração nem em logs (RNF-MDA-003). A EAS e o DADS §16.1 definem a porta `ISecretStore` e a `SecretLease` de vida curta, mas deixam pendente como falar com o cofre de cada sistema operacional. O app roda em Windows 11 e em distribuições Linux com GNOME, KDE, Cinnamon, Xfce e COSMIC, e não tem backend central.

Restrições:
- o perfil no SQLite guarda só uma `SecretReference` opaca (provedor + chave);
- o segredo não pode aparecer em argumentos de linha de comando (visíveis em `/proc` e no gerenciador de tarefas), em variáveis de ambiente nem em exceções;
- não há fallback silencioso para arquivo: sem cofre, o usuário é avisado e a conexão é salva sem segredo;
- nenhum pacote novo sem necessidade (licença, cadeia de suprimentos).

## Opções consideradas

1. **Windows: API Win32 `CredWriteW`/`CredReadW`/`CredDeleteW` via P/Invoke (`LibraryImport`)** — nativa, sem dependências, credenciais genéricas por usuário com persistência `LOCAL_MACHINE` (não migram com perfil móvel). Contra: código de interop próprio, a ser testado.
2. **Windows: DPAPI (`ProtectedData`) gravando o blob no SQLite** — simples, mas o segredo cifrado passaria a morar no banco local e em backups `.bak`, e o usuário não o vê nem o remove pelo painel do Windows.
3. **Linux: `secret-tool` (libsecret-tools) chamado como processo, segredo pelo stdin** — usa o Secret Service do ambiente (GNOME Keyring, KWallet ≥ 5.97, KeePassXC), sem pacote NuGet; o executável é chamado sem shell e com `ArgumentList`. Contra: depende do pacote `libsecret-tools` instalado; um processo por operação (aceitável: só em salvar, testar e abrir sessão).
4. **Linux: D-Bus direto (Tmds.DBus) na API `org.freedesktop.secrets`** — sem processo externo, mas exige implementar sessão de criptografia do protocolo, prompts e desbloqueio de coleção; mais código e superfície de erro.
5. **Bibliotecas multiplataforma de terceiros (ex.: wrappers de keyring)** — maturidade e manutenção variáveis; nenhuma cobre os dois sistemas com o nível de controle exigido sobre cópias do segredo.

## Decisão

- **Windows:** opção 1. Alvo `MyDataAdministrator/<guid>`, tipo `CRED_TYPE_GENERIC`, persistência `CRED_PERSIST_LOCAL_MACHINE`, blob em UTF-16. Provedor `windows-credential-manager`.
- **Linux:** opção 3. Atributos `application=my-data-administrator` e `key=<guid>`, rótulo "My Data Administrator". O segredo vai pelo stdin em `store` e volta pelo stdout em `lookup`. Provedor `secret-service`.
- Cada referência usa um GUID novo; a chave não carrega nome de conexão, host ou usuário.
- `secret-tool` ausente, Secret Service indisponível ou sessão do Windows sem cofre retornam `Error` da categoria `Dependency`, sem fallback para arquivo.
- O adaptador é escolhido no composition root pelo sistema operacional; em outro sistema, um adaptador "indisponível" responde `Dependency` a todas as operações.

## Consequências

- Nenhum segredo no SQLite, nos backups locais ou nos logs; o usuário vê e remove as credenciais pelas ferramentas do sistema.
- O pacote Linux deve declarar `libsecret-tools` como dependência recomendada (tratar no ADR-MDA-002/empacotamento). Sem ele, conexões com senha não podem ser salvas.
- Strings .NET são imutáveis: na leitura pelo Linux o stdout passa por uma `string` antes de virar o buffer da `SecretLease`. A janela é curta e documentada; o D-Bus direto (opção 4) pode substituir este adaptador se uma PoC mostrar ganho real.
- O código de interop do Windows fica isolado em `Security.Windows` e marcado `[SupportedOSPlatform("windows")]`.
- O Credential Manager aceita no máximo 2560 bytes por credencial (1280 caracteres UTF-16). Segredos maiores retornam `secret.too_long`; tokens longos (por exemplo, de provedores de identidade) exigirão dividir o segredo em várias credenciais, a decidir quando a autenticação por token entrar.

## Validação

- Teste de integração no Windows grava, lê e apaga uma credencial real e confirma que a leitura depois de apagar retorna `NotFound` (pulado fora do Windows ou quando a sessão não tem cofre, como em alguns runners de CI).
- Testes unitários do adaptador Linux com executor de processo falso verificam que o segredo nunca está nos argumentos, que vai pelo stdin e que a ausência do `secret-tool` vira `Dependency`.
- Teste manual em GNOME (Ubuntu/Fedora) e KDE antes de aprovar este ADR.

**Aprovação:** o merge do PR que introduz este ADR o aprova; ao mergear, mude o status para Aprovado e atualize o índice.
