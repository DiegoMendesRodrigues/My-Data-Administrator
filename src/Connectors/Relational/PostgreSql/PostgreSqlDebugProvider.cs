using System.Globalization;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Debugging;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Databases;
using Npgsql;

namespace MyDataAdministrator.Connectors.PostgreSql;

/// <summary>
/// Debugging of PL/pgSQL (ADR-MDA-091): with the pldebugger extension when it can be used, otherwise by instrumentation, where
/// a copy of the routine in <c>pg_temp</c> waits on advisory locks held by a second session. Either way the routine runs inside
/// a transaction that is rolled back unless the user keeps it.
/// </summary>
public sealed class PostgreSqlDebugProvider : IRoutineDebugProvider
{
    private const string RoutineSql = """
        SELECT p.oid, pg_catalog.quote_ident(n.nspname) || '.' || pg_catalog.quote_ident(p.proname), pg_catalog.quote_ident(p.proname),
               p.prokind::text, l.lanname, p.prosecdef, p.prorettype IN ('pg_catalog.trigger'::regtype, 'pg_catalog.event_trigger'::regtype),
               p.prosrc, pg_catalog.pg_get_functiondef(p.oid), p.pronargdefaults::int,
               pg_catalog.pg_is_in_recovery(), pg_catalog.has_database_privilege(pg_catalog.current_database(), 'TEMP'),
               pg_catalog.current_setting('log_min_messages'),
               -- The extension is used only when it can work: loaded by the server, and the user a superuser.
               (SELECT e.extnamespace::pg_catalog.regnamespace::text FROM pg_catalog.pg_extension e
                WHERE e.extname = 'pldbgapi' AND CASE WHEN (SELECT r.rolsuper FROM pg_catalog.pg_roles r WHERE r.rolname = current_user)
                  THEN pg_catalog.current_setting('shared_preload_libraries') LIKE '%plugin_debugger%' ELSE false END)
        FROM pg_catalog.pg_proc p
        JOIN pg_catalog.pg_namespace n ON n.oid = p.pronamespace
        JOIN pg_catalog.pg_language l ON l.oid = p.prolang
        WHERE n.nspname = $1 AND p.proname || '(' || pg_catalog.pg_get_function_identity_arguments(p.oid) || ')' = $2
          AND p.prokind IN ('f', 'p')
        """;

    private const string ParametersSql = """
        SELECT COALESCE(p.proargnames[a.n], ''), COALESCE(p.proargmodes[a.n]::text, 'i'), pg_catalog.format_type(a.type, NULL)
        FROM pg_catalog.pg_proc p, pg_catalog.unnest(COALESCE(p.proallargtypes, p.proargtypes::oid[])) WITH ORDINALITY AS a(type, n)
        WHERE p.oid = $1
        ORDER BY a.n
        """;

    private static readonly string[] NotUndone =
        ["nextval", "setval", "dblink", "pg_terminate_backend", "pg_cancel_backend", "pg_advisory_lock", "program"];

    /// <inheritdoc />
    public async Task<Result<DebugRoutine>> InspectAsync(IDatabaseSession session, string objectId, CancellationToken cancellationToken)
    {
        if (session is not AdoNetSession adoSession)
        {
            return Unsupported("debug.unsupported", "This session cannot debug routines.");
        }

        var read = await ReadAsync(adoSession, objectId, cancellationToken).ConfigureAwait(false);
        return read.IsSuccess ? read.Value.Routine : read.Error;
    }

    /// <inheritdoc />
    public async Task<Result<IDebugRun>> StartAsync(
        IDatabaseSession target,
        IDatabaseSession control,
        DebugRoutine routine,
        IReadOnlyList<DebugArgument> arguments,
        Func<Func<int, IReadOnlyList<DebugVariable>, string>, Result<RoutineInstrumentation>> instrument,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(routine);
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(instrument);
        if (target is not AdoNetSession targetSession || control is not AdoNetSession controlSession)
        {
            return Unsupported("debug.unsupported", "This session cannot debug routines.");
        }

        var read = await ReadAsync(targetSession, routine.ObjectId, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
        {
            return read.Error;
        }

        var catalog = read.Value;
        if (catalog.Routine.Definition != routine.Definition)
        {
            return Error.Conflict("debug.routine_changed", "The routine changed since it was read.");
        }

        if (arguments.Count != routine.Parameters.Count)
        {
            return Error.Validation("debug.arguments", "The arguments do not match the parameters.");
        }

        if (catalog.ExtensionSchema is { } schema)
        {
            var attached = new PostgreSqlExtensionDebugRun(
                targetSession, controlSession, schema, catalog.Oid, catalog.Routine.ValuesHidden, Call(catalog, arguments, catalog.Routine.Name));
            return await PreparedAsync(attached, attached.PrepareAsync(cancellationToken)).ConfigureAwait(false);
        }

        var space = Random.Shared.Next(1, int.MaxValue);
        var marked = instrument((line, variables) => Probe(space, line, variables, catalog.Routine));
        if (marked.IsFailure)
        {
            return marked.Error;
        }

        // The copy is the definition of the server with another name and the marked body.
        var header = $"CREATE OR REPLACE {(catalog.IsProcedure ? "PROCEDURE" : "FUNCTION")} {catalog.Routine.Name}(";
        var body = catalog.Routine.Definition.LastIndexOf(catalog.Routine.Body, StringComparison.Ordinal);
        if (body < 0 || !catalog.Routine.Definition.StartsWith(header, StringComparison.Ordinal))
        {
            return Unsupported("debug.body_unclear", "The definition of the routine could not be read with certainty.");
        }

        var copy = string.Concat(
            $"CREATE {(catalog.IsProcedure ? "PROCEDURE" : "FUNCTION")} pg_temp.{catalog.ShortName}(",
            catalog.Routine.Definition.AsSpan(header.Length, body - header.Length),
            marked.Value.Body,
            catalog.Routine.Definition.AsSpan(body + catalog.Routine.Body.Length));

        var run = new PostgreSqlDebugRun(
            targetSession, controlSession, space, marked.Value.Lines, copy, Call(catalog, arguments, "pg_temp." + catalog.ShortName));
        return await PreparedAsync(run, run.PrepareAsync(cancellationToken)).ConfigureAwait(false);
    }

    private static async Task<Result<IDebugRun>> PreparedAsync(IDebugRun run, Task<Result<Unit>> preparing)
    {
        var prepared = await preparing.ConfigureAwait(false);
        if (prepared.IsFailure)
        {
            await run.DisposeAsync().ConfigureAwait(false);
            return prepared.Error;
        }

        return Result<IDebugRun>.Success(run);
    }

    private static Error Unsupported(string code, string message) => Error.Unsupported(code, message);

    private static string Literal(string text) => "'" + text.Replace("'", "''", StringComparison.Ordinal) + "'";

    private static string Probe(int space, int line, IReadOnlyList<DebugVariable> variables, DebugRoutine routine)
    {
        var shown = routine.ValuesHidden ? [] : variables.Where(v => routine.RecordsReadable || !v.IsRecord).ToList();
        // A function takes at most 100 arguments, so the object is built in pieces.
        var values = shown.Count == 0
            ? "'{}'::pg_catalog.jsonb"
            : string.Join(" || ", shown.Chunk(50).Select(chunk =>
                $"pg_catalog.jsonb_build_object({string.Join(", ", chunk.Select(v => $"{Literal(v.Name.Trim('"'))}, {v.Name}"))})"));
        return string.Create(CultureInfo.InvariantCulture, $"pg_temp.mda_hit({space}, {line}, {values})");
    }

    private static (string Text, IReadOnlyList<string?> Values) Call(
        CatalogRoutine catalog, IReadOnlyList<DebugArgument> arguments, string callee)
    {
        var values = new List<string?>();
        var written = new List<string>();
        var input = 0;
        foreach (var (name, mode, type) in catalog.Arguments)
        {
            if (mode is "o" or "t")
            {
                // CALL wants a place for every OUT parameter; a function call does not.
                if (catalog.IsProcedure && mode == "o")
                {
                    written.Add($"NULL::{type}");
                }

                continue;
            }

            var argument = arguments[input++];
            if (argument.UseDefault)
            {
                continue;
            }

            values.Add(argument.Value);
            var value = string.Create(CultureInfo.InvariantCulture, $"CAST(${values.Count}::text AS {type})");
            var named = name.Length == 0 ? value : $"\"{name.Replace("\"", "\"\"", StringComparison.Ordinal)}\" => {value}";
            written.Add(mode == "v" ? "VARIADIC " + named : named);
        }

        var call = $"{callee}({string.Join(", ", written)})";
        return (catalog.IsProcedure ? "CALL " + call : $"SELECT pg_catalog.to_jsonb(mda_result)::text FROM {call} AS mda_result LIMIT 200", values);
    }

    private static async Task<Result<CatalogRoutine>> ReadAsync(AdoNetSession session, string objectId, CancellationToken cancellationToken)
    {
        if (!RelationalObjectId.TryParse(objectId, out var id)
            || id.Kind is not (DatabaseObjectKind.Function or DatabaseObjectKind.Procedure) || id.Parts.Count != 2)
        {
            return Error.Validation("debug.not_found", "This object is not a routine.");
        }

        var read = await session.RunAsync<CatalogRoutine>(
            async (connection, transaction, token) =>
            {
                var npgsql = (NpgsqlConnection)connection;
                uint oid;
                string name, shortName, kind, language, source, definition, logLevel;
                bool definer, trigger, replica, temp;
                int defaults;
                string? extension;
                await using (var command = Command(npgsql, RoutineSql, id.Parts[0], id.Parts[1]))
                await using (var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false))
                {
                    if (!await reader.ReadAsync(token).ConfigureAwait(false))
                    {
                        return Error.NotFound("debug.not_found", "The routine was not found.");
                    }

                    oid = reader.GetFieldValue<uint>(0);
                    (name, shortName, kind, language) = (reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4));
                    (definer, trigger) = (reader.GetBoolean(5), reader.GetBoolean(6));
                    (source, definition, defaults) = (reader.GetString(7), reader.GetString(8), reader.GetInt32(9));
                    (replica, temp, logLevel) = (reader.GetBoolean(10), reader.GetBoolean(11), reader.GetString(12));
                    extension = reader.IsDBNull(13) ? null : reader.GetString(13);
                }

                var refusal = language != "plpgsql" ? Unsupported("debug.language", "Only PL/pgSQL routines can be debugged.")
                    : definer ? Unsupported("debug.security_definer", "A SECURITY DEFINER routine would run with other privileges in the copy.")
                    : trigger ? Unsupported("debug.trigger", "Trigger functions cannot be called directly.")
                    : replica ? Unsupported("debug.replica", "A replica cannot run the debugging transaction.")
                    : !temp ? Error.Forbidden("debug.no_temp", "The TEMP privilege on this database is needed.")
                    : null;
                if (refusal is not null)
                {
                    return refusal;
                }

                var arguments = new List<(string Name, string Mode, string Type)>();
                await using (var command = new NpgsqlCommand(ParametersSql, npgsql))
                {
                    command.Parameters.Add(new NpgsqlParameter { Value = oid, NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Oid });
                    await using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
                    while (await reader.ReadAsync(token).ConfigureAwait(false))
                    {
                        arguments.Add((reader.GetString(0), reader.GetString(1), reader.GetString(2)));
                    }
                }

                var input = arguments.Where(a => a.Mode is "i" or "b" or "v").ToList();
                var routine = new DebugRoutine(
                    objectId,
                    name,
                    source,
                    [.. input.Select((a, i) => new DebugParameter(a.Name, a.Type, i >= input.Count - defaults))],
                    [.. arguments.Where(a => a.Name.Length > 0).Select(a => $"\"{a.Name.Replace("\"", "\"\"", StringComparison.Ordinal)}\"")],
                    logLevel.StartsWith("debug", StringComparison.Ordinal) || logLevel is "info" or "notice",
                    await RecordsReadableAsync(npgsql, token).ConfigureAwait(false),
                    [.. NotUndone.Where(w => source.Contains(w, StringComparison.OrdinalIgnoreCase))],
                    definition,
                    extension is null);
                return new CatalogRoutine(routine, shortName, kind == "p", arguments, oid, extension);
            },
            cancellationToken).ConfigureAwait(false);
        return read;
    }

    // Whether a record with no value can be read depends on the server version, so it is asked.
    private static async Task<bool> RecordsReadableAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        try
        {
            await using var command = new NpgsqlCommand(
                "DO $$ DECLARE r record; BEGIN PERFORM pg_catalog.jsonb_build_object('r', r); END $$", connection);
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (PostgresException)
        {
            return false;
        }
    }

    private static NpgsqlCommand Command(NpgsqlConnection connection, string sql, params object[] values)
    {
        var command = new NpgsqlCommand(sql, connection);
        foreach (var value in values)
        {
            command.Parameters.Add(new NpgsqlParameter { Value = value });
        }

        return command;
    }

    private sealed record CatalogRoutine(
        DebugRoutine Routine, string ShortName, bool IsProcedure, IReadOnlyList<(string Name, string Mode, string Type)> Arguments,
        uint Oid, string? ExtensionSchema);
}
