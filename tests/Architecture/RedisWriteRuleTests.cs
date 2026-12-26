using System.Text.RegularExpressions;
using Mono.Cecil;
using Mono.Cecil.Cil;
using static MyDataAdministrator.Architecture.Tests.ProductionAssemblies;

namespace MyDataAdministrator.Architecture.Tests;

/// <summary>In the Redis connector only the key editor calls a method that writes (ADR-MDA-081).</summary>
public sealed partial class RedisWriteRuleTests
{
    private const string Editor = "MyDataAdministrator.Connectors.Redis.RedisKeyEditor";

    [GeneratedRegex("^(CreateTransaction|CreateBatch|Publish|ScriptEvaluate|Flush|Lock|GeoAdd|GeoRemove|HyperLogLogAdd|HyperLogLogMerge|Vector(Set)?Add)"
        + "|^Key(Delete|Expire|Persist|Rename|Copy|Move|Restore|Touch|Migrate)"
        + "|^(String|Hash|List|Set|SortedSet|Stream)[A-Za-z]*(Set|Add|Remove|Delete|Push|Pop|Insert|Trim|Move|Increment|Decrement|Append|Store|Acknowledge|Claim|Trim)(Async|If[A-Za-z]*Async|IfNotExistsAsync)?$")]
    private static partial Regex Writes();

    [Fact]
    public void OnlyTheKeyEditor_CallsMethodsThatWrite()
    {
        var path = All.Single(a => a.GetName().Name!.EndsWith("Connectors.Redis", StringComparison.Ordinal)).Location;
        using var module = ModuleDefinition.ReadModule(path);
        var callers = new SortedSet<string>(StringComparer.Ordinal);
        var editorWrites = 0;
        foreach (var type in module.GetTypes())
        {
            // Lambdas and async state machines are nested in the type that declares them.
            var owner = type;
            while (owner.DeclaringType is not null)
            {
                owner = owner.DeclaringType;
            }

            foreach (var instruction in type.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions))
            {
                if ((instruction.OpCode == OpCodes.Call || instruction.OpCode == OpCodes.Callvirt) && instruction.Operand is MethodReference method
                    && method.DeclaringType.Namespace == "StackExchange.Redis" && method.DeclaringType.Name != "Condition"
                    && Writes().IsMatch(method.Name))
                {
                    if (owner.FullName == Editor)
                    {
                        editorWrites++;
                    }
                    else
                    {
                        callers.Add($"{owner.FullName}: {method.Name}");
                    }
                }
            }
        }

        // The rule must see the writes of the editor, or it checks nothing.
        Assert.True(editorWrites > 10, $"Only {editorWrites} writes found in the editor.");
        Assert.Empty(callers);
    }
}
