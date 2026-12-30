using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.Debugging;

/// <summary>An input parameter of a routine.</summary>
/// <param name="Name">Name, empty when the parameter has none.</param>
/// <param name="Type">Type name as the server writes it.</param>
/// <param name="HasDefault">Whether it may be left out.</param>
public sealed record DebugParameter(string Name, string Type, bool HasDefault);

/// <summary>The value given to a parameter.</summary>
/// <param name="UseDefault">Leaves the parameter out of the call.</param>
/// <param name="Value">Text of the value, null for SQL NULL.</param>
public sealed record DebugArgument(bool UseDefault, string? Value);

/// <summary>A routine that can be debugged.</summary>
/// <param name="ObjectId">Connector object ID.</param>
/// <param name="Name">Qualified name.</param>
/// <param name="Body">Source as the server stores it; lines are counted over it.</param>
/// <param name="Parameters">Input parameters, in order.</param>
/// <param name="VariableNames">Names of all parameters, which the body sees as variables.</param>
/// <param name="ValuesHidden">The server would write the values to its own log, so they are not read.</param>
/// <param name="RecordsReadable">Whether a record with no value can be read without an error.</param>
/// <param name="Warnings">Calls found in the body whose effect a rollback does not undo.</param>
/// <param name="Definition">The full definition; a change to it invalidates a confirmation.</param>
/// <param name="Instrumented">A marked copy is debugged, not the routine itself.</param>
public sealed record DebugRoutine(
    string ObjectId,
    string Name,
    string Body,
    IReadOnlyList<DebugParameter> Parameters,
    IReadOnlyList<string> VariableNames,
    bool ValuesHidden,
    bool RecordsReadable,
    IReadOnlyList<string> Warnings,
    string Definition,
    bool Instrumented = true);

/// <summary>How to go on from a stop.</summary>
public enum DebugCommand
{
    /// <summary>Stop at the next statement.</summary>
    Step,

    /// <summary>Stop at the next breakpoint.</summary>
    Continue,
}

/// <summary>Where the routine is stopped, or that it ended.</summary>
/// <param name="Finished">The call ended without error; it waits to be kept or undone.</param>
/// <param name="Line">Line, one based, of the statement about to run.</param>
/// <param name="Variables">JSON object of the variables as text, or null when hidden or finished.</param>
/// <param name="Output">Result of the call, one JSON value per row.</param>
public sealed record DebugStop(bool Finished, int Line, string? Variables, IReadOnlyList<string> Output);

/// <summary>A routine under debugging, inside a transaction.</summary>
public interface IDebugRun : IAsyncDisposable
{
    /// <summary>
    /// Runs until the next stop or the end. The first call starts the routine. A failure of the routine ends the run, and
    /// nothing is kept.
    /// </summary>
    Task<Result<DebugStop>> ResumeAsync(DebugCommand command, CancellationToken cancellationToken);

    /// <summary>Lines to stop at; can change while the routine runs.</summary>
    void SetBreakpoints(IReadOnlyCollection<int> lines);

    /// <summary>Asks a running routine to stop at its next statement.</summary>
    void Pause();

    /// <summary>Ends the run. <paramref name="commit"/> keeps the changes, only after the routine finished.</summary>
    Task<Result<Unit>> FinishAsync(bool commit, CancellationToken cancellationToken);
}

/// <summary>Debugging of routines of a database (ADR-MDA-091).</summary>
public interface IRoutineDebugProvider
{
    /// <summary>Reads a routine, refusing what cannot be debugged faithfully.</summary>
    Task<Result<DebugRoutine>> InspectAsync(IDatabaseSession session, string objectId, CancellationToken cancellationToken);

    /// <summary>
    /// Prepares the run in a transaction of <paramref name="target"/>, with <paramref name="control"/> holding the stops.
    /// </summary>
    /// <param name="target">Session that runs the routine.</param>
    /// <param name="control">Another session of the same database.</param>
    /// <param name="routine">What <see cref="InspectAsync"/> returned.</param>
    /// <param name="arguments">One per input parameter.</param>
    /// <param name="instrument">Marks the body with the probes this provider writes.</param>
    /// <param name="cancellationToken">Cancels the preparation.</param>
    Task<Result<IDebugRun>> StartAsync(
        IDatabaseSession target,
        IDatabaseSession control,
        DebugRoutine routine,
        IReadOnlyList<DebugArgument> arguments,
        Func<Func<int, IReadOnlyList<DebugVariable>, string>, Result<RoutineInstrumentation>> instrument,
        CancellationToken cancellationToken);
}
