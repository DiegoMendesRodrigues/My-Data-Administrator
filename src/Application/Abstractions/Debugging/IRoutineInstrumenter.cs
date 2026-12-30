using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.Debugging;

/// <summary>A variable a statement can see.</summary>
/// <param name="Name">The name as written in the routine, which is also an expression that reads it.</param>
/// <param name="IsRecord">Declared as <c>record</c>: reading it before a value is assigned may fail.</param>
public sealed record DebugVariable(string Name, bool IsRecord);

/// <summary>A routine body with a probe before every statement, on the line of the statement.</summary>
/// <param name="Body">The new body; it has the same number of lines as the original.</param>
/// <param name="Lines">The lines, one based, that have a probe, where a debugger can stop.</param>
public sealed record RoutineInstrumentation(string Body, IReadOnlyList<int> Lines);

/// <summary>Marks the statements of a PL/pgSQL body (ADR-MDA-091).</summary>
public interface IRoutineInstrumenter
{
    /// <summary>
    /// Writes a call of <paramref name="probe"/> before every statement. A body that is not understood with certainty, that
    /// controls transactions or that uses the name of the probe variable is refused.
    /// </summary>
    /// <param name="body">The body as stored by the server.</param>
    /// <param name="parameters">Names of the parameters of the routine.</param>
    /// <param name="probe">Gives a boolean expression, on one line, for a line and the variables visible there.</param>
    Result<RoutineInstrumentation> Instrument(
        string body, IReadOnlyList<string> parameters, Func<int, IReadOnlyList<DebugVariable>, string> probe);
}
