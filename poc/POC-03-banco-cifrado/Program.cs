using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

// POC-03 (ADR-MDA-053): o que o banco local cifrado precisa do SQLite3 Multiple Ciphers.
SQLitePCL.Batteries_V2.Init();

var dir = Directory.CreateTempSubdirectory("poc03").FullName;
var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
var failures = 0;

Check("versão do SQLite e do MC", () =>
{
    using var c = Open(P("v.db"));
    Console.WriteLine($"  sqlite {Scalar(c, "SELECT sqlite_version()")}, {Scalar(c, "SELECT sqlite3mc_version()")}");
});

Check("banco comum, sem chave, grava e abre somente leitura", () =>
{
    Create(P("plain.db"), null);
    Require(IsPlain(P("plain.db")), "o arquivo deveria estar em claro");
    using var c = Open(P("plain.db"), null, SqliteOpenMode.ReadOnly);
    Require(Count(c) == 1000, "linhas");
});

Check("banco cifrado: cabeçalho não está em claro, abre com a chave, recusa sem ela e com outra", () =>
{
    Create(P("secret.db"), key);
    Require(!IsPlain(P("secret.db")), "cabeçalho em claro");
    using (var c = Open(P("secret.db"), key))
    {
        Require(Count(c) == 1000, "linhas");
        Require(Scalar(c, "PRAGMA integrity_check") == "ok", "integridade");
    }

    Require(Fails(() => { using var c = Open(P("secret.db")); Count(c); }), "abriu sem chave");
    Require(Fails(() => { using var c = Open(P("secret.db"), key[..^1] + (key[^1] == '0' ? '1' : '0')); Count(c); }), "abriu com outra chave");
});

Check("cópia do banco em claro seguida de PRAGMA rekey cifra sem tocar no original", () =>
{
    var before = SHA256.HashData(File.ReadAllBytes(P("plain.db")));
    File.Copy(P("plain.db"), P("rekeyed.db"));
    using (var c = Open(P("rekeyed.db")))
    {
        Execute(c, $"PRAGMA rekey = '{key}'");
    }

    Require(!IsPlain(P("rekeyed.db")), "continua em claro");
    using var r = Open(P("rekeyed.db"), key);
    Require(Count(r) == 1000 && Scalar(r, "PRAGMA integrity_check") == "ok", "conteúdo");
    Require(SHA256.HashData(File.ReadAllBytes(P("plain.db"))).SequenceEqual(before), "o original mudou");
});

Check("API de backup: cifrado para cifrado", () =>
{
    using (var source = Open(P("secret.db"), key, SqliteOpenMode.ReadOnly))
    using (var target = Open(P("backup.db"), key))
    {
        source.BackupDatabase(target);
    }

    Require(!IsPlain(P("backup.db")), "backup em claro");
    using var c = Open(P("backup.db"), key);
    Require(Count(c) == 1000, "linhas");
});

Info("API de backup: claro para cifrado", () =>
{
    using (var source = Open(P("plain.db"), null, SqliteOpenMode.ReadOnly))
    using (var target = Open(P("backup2.db"), key))
    {
        source.BackupDatabase(target);
    }

    Console.WriteLine($"  destino em claro: {IsPlain(P("backup2.db"))}");
});

Info("VACUUM INTO a partir de um banco cifrado", () =>
{
    using (var c = Open(P("secret.db"), key))
    {
        Execute(c, $"VACUUM INTO '{P("vacuum.db")}'");
    }

    Console.WriteLine($"  destino em claro: {IsPlain(P("vacuum.db"))}");
});

Check("EF Core sobre o banco cifrado", () =>
{
    var connection = new SqliteConnectionStringBuilder { DataSource = P("ef.db"), Password = key, Pooling = false }.ToString();
    using var db = new Context(new DbContextOptionsBuilder<Context>().UseSqlite(connection).Options);
    db.Database.EnsureCreated();
    db.Items.Add(new Item { Name = "a" });
    db.SaveChanges();
    Require(db.Items.Count() == 1 && !IsPlain(P("ef.db")), "EF");
});

SqliteConnection.ClearAllPools();
try { Directory.Delete(dir, true); } catch (IOException) { }
Console.WriteLine(failures == 0 ? "PoC aprovada" : $"PoC reprovada: {failures} falha(s)");
return failures == 0 ? 0 : 1;

string P(string name) => Path.Combine(dir, name);

void Check(string name, Action action)
{
    try { action(); Console.WriteLine($"OK    {name}"); }
    catch (Exception ex) { failures++; Console.WriteLine($"FALHA {name}: {ex.Message}"); }
}

void Info(string name, Action action)
{
    try { Console.WriteLine($"INFO  {name}"); action(); }
    catch (Exception ex) { Console.WriteLine($"  não suportado: {ex.Message}"); }
}

static void Require(bool condition, string what)
{
    if (!condition) { throw new InvalidOperationException(what); }
}

static bool Fails(Action action)
{
    try { action(); return false; }
    catch (SqliteException) { return true; }
}

static bool IsPlain(string path)
{
    using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
    var header = new byte[16];
    stream.ReadExactly(header);
    return header.AsSpan().SequenceEqual("SQLite format 3\0"u8);
}

static SqliteConnection Open(string path, string? password = null, SqliteOpenMode mode = SqliteOpenMode.ReadWriteCreate)
{
    var builder = new SqliteConnectionStringBuilder { DataSource = path, Mode = mode, Pooling = false };
    if (password is not null) { builder.Password = password; }
    var connection = new SqliteConnection(builder.ToString());
    connection.Open();
    return connection;
}

static void Create(string path, string? password)
{
    using var c = Open(path, password);
    Execute(c, "CREATE TABLE t(id INTEGER PRIMARY KEY, name TEXT); WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i+1 FROM n WHERE i<1000) INSERT INTO t SELECT i, 'linha ' || i FROM n");
}

static void Execute(SqliteConnection c, string sql)
{
    using var command = c.CreateCommand();
    command.CommandText = sql;
    command.ExecuteNonQuery();
}

static string? Scalar(SqliteConnection c, string sql)
{
    using var command = c.CreateCommand();
    command.CommandText = sql;
    return command.ExecuteScalar()?.ToString();
}

static long Count(SqliteConnection c) => long.Parse(Scalar(c, "SELECT count(*) FROM t")!);

public sealed class Item
{
    public int Id { get; set; }

    public string Name { get; set; } = "";
}

public sealed class Context(DbContextOptions<Context> options) : DbContext(options)
{
    public DbSet<Item> Items => Set<Item>();
}
