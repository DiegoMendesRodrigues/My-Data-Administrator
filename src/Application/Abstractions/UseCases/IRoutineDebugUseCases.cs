using MyDataAdministrator.Application.Abstractions.Debugging;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>A routine shown before debugging.</summary>
/// <param name="Name">Qualified name.</param>
/// <param name="Body">Source; lines are counted over it.</param>
/// <param name="Lines">Lines that can have a breakpoint.</param>
/// <param name="Parameters">Input parameters.</param>
/// <param name="ValuesHidden">Variables are not read, because the server would log them.</param>
/// <param name="Warnings">Calls whose effect is not undone.</param>
/// <param name="Instrumented">A marked copy is debugged, not the routine itself.</param>
public sealed record DebugRoutineDto(
    string Name,
    string Body,
    IReadOnlyList<int> Lines,
    IReadOnlyList<DebugParameter> Parameters,
    bool ValuesHidden,
    IReadOnlyList<string> Warnings, bool Instrumented = true);

/// <summary>Asks to debug a routine of an open connection.</summary>
/// <param name="SessionId">A session of the connection and database that have the routine.</param>
/// <param name="ObjectId">Connector object ID.</param>
/// <param name="Arguments">One per input parameter.</param>
/// <param name="ConfirmationToken">Given back after the user confirmed.</param>
public sealed record DebugStartRequest(
    Guid SessionId, string ObjectId, IReadOnlyList<DebugArgument> Arguments, string? ConfirmationToken = null);

/// <summary>A started debugging, or the question to ask before it.</summary>
/// <param name="DebugId">Identifies the debugging in the other calls; null when a confirmation is needed.</param>
/// <param name="Confirmation">What to confirm.</param>
public sealed record DebugStartDto(Guid? DebugId, ConfirmationRequestDto? Confirmation);

/// <summary>Debugging of routines (ADR-MDA-091, RF-MDA-028). Values of variables are never logged nor audited.</summary>
public interface IRoutineDebugUseCases
{
    /// <summary>Reads a routine, refusing what cannot be debugged.</summary>
    Task<Result<DebugRoutineDto>> InspectAsync(Guid sessionId, string objectId, CancellationToken cancellationToken);

    /// <summary>Opens two sessions of its own and prepares the run; nothing of the routine runs before the first resume.</summary>
    Task<Result<DebugStartDto>> StartAsync(DebugStartRequest request, CancellationToken cancellationToken);

    /// <summary>Runs to the next stop or the end. A failure ends the debugging and undoes everything.</summary>
    Task<Result<DebugStop>> ResumeAsync(
        Guid debugId, DebugCommand command, IReadOnlyCollection<int> breakpoints, CancellationToken cancellationToken);

    /// <summary>Changes the breakpoints of a running routine.</summary>
    void SetBreakpoints(Guid debugId, IReadOnlyCollection<int> breakpoints);

    /// <summary>Asks a running routine to stop at its next statement.</summary>
    void Pause(Guid debugId);

    /// <summary>Ends the debugging; <paramref name="commit"/> keeps the changes of a finished routine.</summary>
    Task<Result<Unit>> FinishAsync(Guid debugId, bool commit, CancellationToken cancellationToken);
}
