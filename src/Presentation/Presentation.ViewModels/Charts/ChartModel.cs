using System.Globalization;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;

namespace MyDataAdministrator.Presentation.ViewModels.Charts;

/// <summary>Kind of chart of a result (RF-MDA-037, ADR-MDA-075).</summary>
public enum ChartKind
{
    /// <summary>Bars side by side.</summary>
    Bar,

    /// <summary>One line per series.</summary>
    Line,

    /// <summary>Points over two numeric axes.</summary>
    Scatter,

    /// <summary>Shares of one series.</summary>
    Pie,
}

/// <summary>One series: a value per category, <c>null</c> where there is none.</summary>
/// <param name="Name">Column of the values.</param>
/// <param name="Values">Values, in the order of the categories.</param>
public sealed record ChartSeries(string Name, IReadOnlyList<double?> Values);

/// <summary>What a chart draws, with no drawing in it.</summary>
/// <param name="Kind">Kind of chart.</param>
/// <param name="Categories">Text of the X values.</param>
/// <param name="X">Numbers of the X values of a scatter chart; empty otherwise.</param>
/// <param name="Series">Series.</param>
public sealed record ChartModel(ChartKind Kind, IReadOnlyList<string> Categories, IReadOnlyList<double> X, IReadOnlyList<ChartSeries> Series);

/// <summary>A built chart and what was left out of it.</summary>
/// <param name="Model">The chart.</param>
/// <param name="Notes">Notices about cuts.</param>
public sealed record ChartBuild(ChartModel Model, IReadOnlyList<string> Notes);

/// <summary>Turns columns of rows into a chart; values that are not numbers are a failure, never a guess.</summary>
public static class ChartBuilder
{
    /// <summary>Most points drawn.</summary>
    public const int MaxPoints = 1_000;

    /// <summary>Most series drawn.</summary>
    public const int MaxSeries = 10;

    /// <summary>Builds the chart of <paramref name="rows"/>: the column <paramref name="category"/> against the values.</summary>
    public static Result<ChartBuild> Build(
        ChartKind kind,
        IReadOnlyList<string> columns,
        IReadOnlyList<IReadOnlyList<object?>> rows,
        int category,
        IReadOnlyList<int> values)
    {
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(values);
        if (rows.Count == 0)
        {
            return Invalid(Strings.ChartNoRows);
        }

        if (values.Count == 0 || category < 0 || category >= columns.Count)
        {
            return Invalid(Strings.ChartNoValues);
        }

        var notes = new List<string>();
        if (rows.Count > MaxPoints)
        {
            notes.Add(Strings.Format(Strings.ChartCutPoints, MaxPoints));
        }

        var chosen = values;
        if (kind == ChartKind.Pie && chosen.Count > 1)
        {
            notes.Add(Strings.ChartPieOne);
            chosen = [chosen[0]];
        }
        else if (chosen.Count > MaxSeries)
        {
            notes.Add(Strings.Format(Strings.ChartCutSeries, MaxSeries));
            chosen = [.. chosen.Take(MaxSeries)];
        }

        var taken = rows.Take(MaxPoints).ToList();
        var x = new List<double>();
        if (kind == ChartKind.Scatter)
        {
            // Rows with no X have nowhere to go.
            taken = [.. taken.Where(r => r[category] is not null)];
            foreach (var row in taken)
            {
                if (Number(row[category]) is not { } position)
                {
                    return Invalid(Strings.ChartScatterX);
                }

                x.Add(position);
            }

            if (taken.Count == 0)
            {
                return Invalid(Strings.ChartNoRows);
            }
        }

        var series = new List<ChartSeries>();
        foreach (var column in chosen)
        {
            var numbers = new double?[taken.Count];
            for (var i = 0; i < taken.Count; i++)
            {
                if (taken[i][column] is not { } value)
                {
                    continue;
                }

                if (Number(value) is not { } number)
                {
                    return Invalid(Strings.Format(Strings.ChartNotNumeric, columns[column]));
                }

                if (kind == ChartKind.Pie && number < 0)
                {
                    return Invalid(Strings.ChartPieNegative);
                }

                numbers[i] = number;
            }

            series.Add(new ChartSeries(columns[column], numbers));
        }

        var names = taken.Select(r => r[category] switch
        {
            null => Strings.WorkspaceNull,
            var value => Workspaces.ResultGridViewModel.Format(value),
        }).ToList();
        return new ChartBuild(new ChartModel(kind, names, x, series), notes);
    }

    private static Error Invalid(string message) => Error.Validation("chart.invalid", message);

    private static double? Number(object? value) => value switch
    {
        byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal =>
            Convert.ToDouble(value, CultureInfo.InvariantCulture) is var number && double.IsFinite(number) ? number : null,
        System.Numerics.BigInteger big => (double)big,
        _ => null,
    };
}
