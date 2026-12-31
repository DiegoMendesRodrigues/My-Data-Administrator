using MyDataAdministrator.Application.Abstractions.Sql;

namespace MyDataAdministrator.Engines.Sql;

/// <summary>
/// The lexical rules of a dialect: one configuration, not one class per dialect. Rules that decide
/// where a string or comment ends matter for safety, since the read-only guard classifies what the
/// lexer sees and the server runs what the server sees.
/// </summary>
internal sealed record SqlLexerProfile(string DialectId)
{
    /// <summary>Block comments nest (PostgreSQL, DuckDB, T-SQL).</summary>
    public bool NestedComments { get; init; }

    /// <summary><c>$tag$ ... $tag$</c> bodies (PostgreSQL, DuckDB).</summary>
    public bool DollarQuoting { get; init; }

    /// <summary><c>E'...'</c> strings take backslash escapes (PostgreSQL, DuckDB).</summary>
    public bool EscapeStrings { get; init; }

    /// <summary><c>#</c> starts a line comment (MySQL, MariaDB).</summary>
    public bool HashComments { get; init; }

    /// <summary><c>--</c> is a comment only when followed by a space or a control character (MySQL, MariaDB).</summary>
    public bool DashDashNeedsSpace { get; init; }

    /// <summary>A lone carriage return also ends a line comment (PostgreSQL, DuckDB).</summary>
    public bool CarriageReturnEndsComment { get; init; }

    /// <summary>Every character above ASCII may be part of a word (PostgreSQL, DuckDB), so <c>€$$</c> is a name and not an opening quote.</summary>
    public bool NonAsciiWords { get; init; }

    /// <summary>Only ASCII white space separates words (PostgreSQL); a no-break space is part of a name.</summary>
    public bool AsciiSpacesOnly { get; init; }

    /// <summary><c>/*! ... */</c> and <c>/*M! ... */</c> are code, not comments (MySQL, MariaDB).</summary>
    public bool ExecutableComments { get; init; }

    /// <summary><c>[name]</c> quotes an identifier, with <c>]]</c> inside (T-SQL, SQLite).</summary>
    public bool Brackets { get; init; }

    /// <summary>Backticks quote an identifier (MySQL, MariaDB, SQLite).</summary>
    public bool Backticks { get; init; }

    /// <summary>
    /// Whether a backslash may escape the next character in ordinary strings: depends on a server mode
    /// (<c>NO_BACKSLASH_ESCAPES</c>), so the classifier reads the text under both readings and keeps the more
    /// restrictive result.
    /// </summary>
    public bool BackslashAmbiguous { get; init; }

    /// <summary>A line with only <c>GO</c> separates batches (T-SQL).</summary>
    public bool GoSeparator { get; init; }

    /// <summary>A <c>DELIMITER xx</c> line changes the terminator (MySQL, MariaDB).</summary>
    public bool DelimiterCommand { get; init; }

    /// <summary>A trigger body is <c>BEGIN ... END</c> with semicolons inside (SQLite).</summary>
    public bool TriggerBodies { get; init; }

    /// <summary>A function body may be <c>BEGIN ATOMIC ... END</c> with semicolons inside (PostgreSQL 14+).</summary>
    public bool AtomicBodies { get; init; }

    /// <summary><c>q'[...]'</c> strings with a chosen delimiter (Oracle).</summary>
    public bool AlternativeQuoting { get; init; }

    /// <summary>
    /// A line with only <c>/</c> ends a statement, and a PL/SQL block (<c>BEGIN</c>, <c>DECLARE</c>, <c>CREATE PROCEDURE</c>...)
    /// ends only there, with its semicolons inside (Oracle).
    /// </summary>
    public bool SlashTerminator { get; init; }

    /// <summary>
    /// <c>SET TERM x y</c> changes the terminator, and <c>EXECUTE BLOCK</c>, <c>CREATE TRIGGER|PROCEDURE|FUNCTION|PACKAGE</c> bodies are
    /// <c>BEGIN ... END</c> blocks, nested, with semicolons inside (Firebird).
    /// </summary>
    public bool PsqlBodies { get; init; }

    /// <summary>The semicolon is optional between statements, so a statement keyword inside a statement starts another one (T-SQL).</summary>
    public bool OptionalTerminator { get; init; }

    /// <summary>Statements that only read, besides the usual ones (DuckDB: <c>FROM t</c>, <c>SUMMARIZE</c>, <c>PIVOT</c>...).</summary>
    public IReadOnlySet<string> ExtraReadStarts { get; init; } = new HashSet<string>();

    /// <summary>A function can be called by its name between double quotes, <c>"set_config"(...)</c> (PostgreSQL).</summary>
    public bool QuotedFunctionNames { get; init; }

    /// <summary>
    /// <c>"..."</c> is, or may be, a value and not a name: MySQL and MariaDB depend on a server mode, SQLite takes an unknown name as a
    /// string, and the JSON commands and the document databases write their values this way.
    /// </summary>
    public bool DoubleQuotedValues => DialectId is not
        (SqlDialectIds.TSql or SqlDialectIds.PgSql or SqlDialectIds.Oracle or SqlDialectIds.Firebird or SqlDialectIds.Db2 or SqlDialectIds.DuckDb);

    /// <summary>Functions that a <c>SELECT</c> can call to change the server or leave the read-only mode (PostgreSQL, T-SQL).</summary>
    public IReadOnlySet<string> SideEffectFunctions { get; init; } = new HashSet<string>();

    /// <summary>The profile of a dialect, <c>ansi</c> when unknown.</summary>
    public static SqlLexerProfile For(string dialectId) => dialectId switch
    {
        SqlDialectIds.TSql => TSql,
        SqlDialectIds.PgSql => PgSql,
        SqlDialectIds.MySql => MySql with { DialectId = SqlDialectIds.MySql },
        SqlDialectIds.MariaDb => MySql with { DialectId = SqlDialectIds.MariaDb },
        SqlDialectIds.Sqlite => Sqlite,
        SqlDialectIds.DuckDb => DuckDb,
        SqlDialectIds.Oracle => Oracle,
        SqlDialectIds.Firebird => Firebird,
        SqlDialectIds.Db2 => Db2,
        SqlDialectIds.MongoDb => Ansi with { DialectId = SqlDialectIds.MongoDb },
        SqlDialectIds.Redis => Ansi with { DialectId = SqlDialectIds.Redis },
        _ => Ansi,
    };

    /// <summary>
    /// The profile that judges what a connection may run. An ODBC source of unknown dialect (key <c>odbc</c> or <c>ansi</c>) may be a
    /// SQL Server, where <c>SELECT 1 EXEC p</c> is two statements, and nothing but this reading protects a read-only profile there.
    /// </summary>
    public static SqlLexerProfile ForConnection(ISqlDialectRegistry dialects, string connectorId)
    {
        var profile = For(dialects.Resolve(connectorId).Id);
        return connectorId is "odbc" or SqlDialectIds.Ansi ? profile with { OptionalTerminator = true } : profile;
    }

    private static readonly SqlLexerProfile TSql = new(SqlDialectIds.TSql)
    {
        NestedComments = true,
        Brackets = true,
        GoSeparator = true,
        OptionalTerminator = true,

        // The text they carry runs on another server, and is not seen here.
        SideEffectFunctions = new HashSet<string>(StringComparer.Ordinal) { "OPENQUERY", "OPENROWSET" },
    };

    private static readonly SqlLexerProfile PgSql = new(SqlDialectIds.PgSql)
    {
        NestedComments = true,
        DollarQuoting = true,
        EscapeStrings = true,
        AtomicBodies = true,
        CarriageReturnEndsComment = true,
        NonAsciiWords = true,
        AsciiSpacesOnly = true,
        QuotedFunctionNames = true,
        SideEffectFunctions = new HashSet<string>(StringComparer.Ordinal)
        {
            "SET_CONFIG", "SETVAL", "DBLINK", "DBLINK_EXEC", "DBLINK_SEND_QUERY", "DBLINK_CONNECT", "DBLINK_CONNECT_U",
            "LO_IMPORT", "LO_EXPORT", "LO_UNLINK", "LO_CREATE", "LO_CREAT", "LO_PUT", "LOWRITE", "LO_FROM_BYTEA", "LO_TRUNCATE", "LO_TRUNCATE64",
            "PG_TERMINATE_BACKEND", "PG_CANCEL_BACKEND", "PG_RELOAD_CONF", "PG_ROTATE_LOGFILE", "PG_SWITCH_WAL", "PG_PROMOTE",
            "PG_CREATE_RESTORE_POINT", "PG_BACKUP_START", "PG_BACKUP_STOP", "PG_WAL_REPLAY_PAUSE", "PG_WAL_REPLAY_RESUME",
            "PG_CREATE_PHYSICAL_REPLICATION_SLOT", "PG_CREATE_LOGICAL_REPLICATION_SLOT", "PG_DROP_REPLICATION_SLOT",
            "PG_COPY_PHYSICAL_REPLICATION_SLOT", "PG_COPY_LOGICAL_REPLICATION_SLOT", "PG_REPLICATION_SLOT_ADVANCE", "PG_SYNC_REPLICATION_SLOTS",
            "PG_LOGICAL_SLOT_GET_CHANGES", "PG_LOGICAL_SLOT_GET_BINARY_CHANGES", "PG_REPLICATION_ORIGIN_CREATE", "PG_REPLICATION_ORIGIN_DROP",
            "PG_REPLICATION_ORIGIN_ADVANCE", "PG_REPLICATION_ORIGIN_SESSION_SETUP", "PG_REPLICATION_ORIGIN_SESSION_RESET",
            "PG_REPLICATION_ORIGIN_XACT_SETUP", "PG_REPLICATION_ORIGIN_XACT_RESET",
            "PG_START_BACKUP", "PG_STOP_BACKUP", "PG_LOG_STANDBY_SNAPSHOT", "PG_IMPORT_SYSTEM_COLLATIONS", "PG_NOTIFY",
            "PG_FILE_WRITE", "PG_FILE_SYNC", "PG_FILE_RENAME", "PG_FILE_UNLINK",
            "PG_LOGICAL_EMIT_MESSAGE", "PG_STAT_RESET", "PG_STAT_RESET_SHARED", "PG_STAT_RESET_SINGLE_TABLE_COUNTERS",
            "PG_STAT_RESET_SINGLE_FUNCTION_COUNTERS", "PG_STAT_RESET_SLRU", "PG_STAT_RESET_REPLICATION_SLOT", "PG_STAT_RESET_SUBSCRIPTION_STATS",
            "PG_STAT_RESET_BACKEND_STATS", "PG_STAT_STATEMENTS_RESET",
        },
    };

    private static readonly SqlLexerProfile MySql = new(SqlDialectIds.MySql)
    {
        HashComments = true,
        DashDashNeedsSpace = true,
        ExecutableComments = true,
        Backticks = true,
        BackslashAmbiguous = true,
        DelimiterCommand = true,
    };

    private static readonly SqlLexerProfile Sqlite = new(SqlDialectIds.Sqlite)
    {
        Brackets = true,
        Backticks = true,
        TriggerBodies = true,
    };

    private static readonly SqlLexerProfile Oracle = new(SqlDialectIds.Oracle)
    {
        AlternativeQuoting = true,
        SlashTerminator = true,
    };

    private static readonly SqlLexerProfile Firebird = new(SqlDialectIds.Firebird)
    {
        AlternativeQuoting = true,
        PsqlBodies = true,
    };

    /// <summary>SQL PL: <c>BEGIN ... END</c> bodies of routines and triggers keep their semicolons.</summary>
    private static readonly SqlLexerProfile Db2 = new(SqlDialectIds.Db2)
    {
        PsqlBodies = true,
    };

    private static readonly SqlLexerProfile DuckDb = new(SqlDialectIds.DuckDb)
    {
        NestedComments = true,
        DollarQuoting = true,
        EscapeStrings = true,
        CarriageReturnEndsComment = true,
        NonAsciiWords = true,
        ExtraReadStarts = new HashSet<string>(StringComparer.Ordinal) { "FROM", "SUMMARIZE", "PIVOT", "UNPIVOT" },
    };

    /// <summary>Conservative: every quoting form of the other dialects is recognised, and backslashes are read both ways.</summary>
    private static readonly SqlLexerProfile Ansi = new(SqlDialectIds.Ansi)
    {
        DollarQuoting = true,
        Brackets = true,
        Backticks = true,
        EscapeStrings = true,
        BackslashAmbiguous = true,
    };
}
