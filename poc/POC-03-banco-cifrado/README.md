# POC-03: banco local cifrado (ADR-MDA-053)

Prova o SQLite3 Multiple Ciphers (`SQLite3MC.PCLRaw.bundle` 2.8.0, SQLite 3.54.1) com `Microsoft.Data.Sqlite.Core` e EF Core 10. Fora da solution e do CI do produto; o workflow `poc-banco.yml` roda em Windows e Ubuntu.

```powershell
dotnet run -c Release --project poc/POC-03-banco-cifrado
```

## Resultados (Windows 11, 31/12/2026)

| Critério | Resultado |
|---|---|
| Banco comum, sem chave, grava e abre somente leitura | Passou |
| Banco cifrado não tem o cabeçalho em claro e só abre com a chave | Passou |
| Copiar o banco em claro e aplicar `PRAGMA rekey` na cópia cifra sem tocar no original | Passou |
| API de backup de cifrado para cifrado | Passou |
| API de backup de claro para cifrado | **Não suportado** (`incompatible source and target databases`) |
| `VACUUM INTO` a partir de um banco cifrado | A cópia sai cifrada |
| EF Core sobre banco cifrado | Passou |

**Consequência para o desenho:** a migração copia o arquivo e cifra a cópia com `PRAGMA rekey`, em vez de usar a API de backup.

O cofre do sistema com e sem disponibilidade é coberto pelos testes do produto, com cofre falso.
