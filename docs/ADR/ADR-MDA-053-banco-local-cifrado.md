# ADR-MDA-053 — Banco local cifrado

| Campo | Valor |
|---|---|
| Status | **Aprovado** pelo responsável pelo produto em 2026-12-22 (cifrar o banco local). A aprovação veio antes da redação; as escolhas abaixo podem ser revistas. **Não implementado.** |
| Data | 2026-12-22 |
| Requisitos | RNF de segurança da EFT §23; ADR-MDA-003, 006, 016 |
| Substitui | — |

## Contexto

O banco local (`mda.db`) guarda perfis de conexão, histórico de SQL, rascunhos, tarefas agendadas, auditoria, métricas e alertas. Senhas e chaves ficam no cofre do sistema, mas textos de SQL podem conter dados sensíveis e ficam legíveis para quem lê os arquivos da conta do usuário ou um backup deles.

## Opções

1. **Cifrar o arquivo inteiro com SQLite3 Multiple Ciphers** (`SQLite3MC.PCLRaw.bundle`, MIT, 2.8.0 de 10/12/2026). Cobre todas as tabelas sem mudar o modelo nem as consultas.
2. **SQLCipher** pelos bundles do SQLitePCLRaw: os pacotes `bundle_e_sqlcipher` e `bundle_e_sqlite3mc` 2.1.x estão marcados como obsoletos no NuGet. Descartado.
3. **Cifrar colunas com AES-GCM do .NET.** Sem pacote novo, mas deixa nomes, datas e estrutura em claro e exige tocar em cada repositório.
4. **Só a cifra de disco do sistema** (BitLocker, LUKS): não protege contra outro programa do mesmo usuário nem cópias do arquivo.

## Decisão

Opção 1, condicionada a uma PoC.

- **Chave:** 256 bits aleatórios, criada na primeira execução e guardada só no cofre do sistema (`ISecretStore`). Nunca em arquivo nem em log.
- **Sem cofre:** o aplicativo continua funcionando com o banco **sem cifra** e mostra um aviso permanente. Não há chave gravada em arquivo.
- **Chave perdida:** o banco não é apagado nem recriado. A tela de erro explica e permite renomear o arquivo e começar outro, por ação explícita.
- **Migração:** copiar o banco atual para um novo cifrado, conferir, trocar os arquivos e **remover as cópias em claro** (inclusive os `.bak` de migrações), depois de a cópia cifrada abrir.
- **Backups de migração** passam a ser cifrados com a mesma chave.

## Consequências

- Abrir o aplicativo passa a depender do cofre. Copiar o banco para outra máquina exige a chave.
- O provedor nativo do SQLite é um só por processo: o conector SQLite passa a usar a mesma biblioteca. A PoC precisa provar que ele abre bancos comuns sem chave.
- Não protege contra um programa que rode como o usuário e leia o cofre.
- Um pacote nativo novo para Windows e Linux (linha em `THIRD-PARTY-NOTICES.md`).

## Validação (PoC antes do código)

1. Compatibilidade do bundle com `Microsoft.Data.Sqlite.Core` e a versão do SQLitePCLRaw em uso.
2. Contrato do conector SQLite inteiro com o novo provedor.
3. Migração interrompida no meio não perde dados.
4. Windows e Linux, com e sem cofre.
