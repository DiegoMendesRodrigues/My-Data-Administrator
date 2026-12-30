using System.Text.RegularExpressions;
using Mono.Cecil;
using Mono.Cecil.Cil;
using static MyDataAdministrator.Architecture.Tests.ProductionAssemblies;

namespace MyDataAdministrator.Architecture.Tests;

/// <summary>
/// In a non-relational connector only the types whose names end in <c>Editor</c> or <c>ContainerAdmin</c> call a method that
/// writes (ADR-MDA-081, ADR-MDA-096); MongoDB commands are also run by its closed list of reads.
/// </summary>
public sealed partial class NonRelationalWriteRuleTests
{
    [GeneratedRegex("^(CreateTransaction|CreateBatch|Publish|ScriptEvaluate|Flush|Lock|StreamCreateConsumerGroup|GeoAdd|GeoRemove|HyperLogLogAdd|HyperLogLogMerge|Vector(Set)?Add)"
        + "|^Key(Delete|Expire|Persist|Rename|Copy|Move|Restore|Touch|Migrate)"
        + "|^(String|Hash|List|Set|SortedSet|Stream)[A-Za-z]*(Set|Add|Remove|Delete|Push|Pop|Insert|Trim|Move|Increment|Decrement|Append|Store|Acknowledge|Claim|Trim)(Async|If[A-Za-z]*Async|IfNotExistsAsync)?$")]
    private static partial Regex RedisWrites();

    [GeneratedRegex("^(Insert|Update|Replace|Delete|FindOneAnd|BulkWrite|Create|Drop|Rename|RunCommand)")]
    private static partial Regex MongoWrites();

    [Theory]
    [InlineData("Connectors.Redis", "StackExchange.Redis", 10)]
    [InlineData("Connectors.MongoDb", "MongoDB.Driver", 8)]
    public void OnlyTheWriters_CallMethodsThatWrite(string assembly, string driver, int minimum)
    {
        var redis = driver == "StackExchange.Redis";
        var writes = redis ? RedisWrites() : MongoWrites();
        var path = All.Single(a => a.GetName().Name!.EndsWith(assembly, StringComparison.Ordinal)).Location;
        using var module = ModuleDefinition.ReadModule(path);
        var callers = new SortedSet<string>(StringComparer.Ordinal);
        var found = 0;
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
                    && method.DeclaringType.Namespace.StartsWith(driver, StringComparison.Ordinal)
                    && method.DeclaringType.Name is var declaring && declaring != "Condition"
                    && (redis || declaring.StartsWith("IMongo", StringComparison.Ordinal))
                    && writes.IsMatch(method.Name))
                {
                    if (owner.Name.EndsWith("Editor", StringComparison.Ordinal) || owner.Name.EndsWith("ContainerAdmin", StringComparison.Ordinal))
                    {
                        found++;
                    }
                    else if (owner.Name != "MongoDbReadCommands")
                    {
                        callers.Add($"{owner.FullName}: {method.Name}");
                    }
                }
            }
        }

        // The rule must see the writes of the writers, or it checks nothing.
        Assert.True(found >= minimum, $"Only {found} writes found in the writers.");
        Assert.Empty(callers);
    }

    /// <summary>In an HTTP connector writes leave through one helper, which only the writers call.</summary>
    [Theory]
    [InlineData("Connectors.CouchDb", "CouchDbHttp", 4)]
    [InlineData("Connectors.Couchbase", "CouchbaseHttp", 3)]
    [InlineData("Connectors.Cassandra", "CassandraWrites", 2)]
    public void OnlyTheWriters_SendHttpWrites(string assembly, string helper, int minimum)
    {
        var path = All.Single(a => a.GetName().Name!.EndsWith(assembly, StringComparison.Ordinal)).Location;
        using var module = ModuleDefinition.ReadModule(path);
        var callers = new SortedSet<string>(StringComparer.Ordinal);
        var found = 0;
        foreach (var type in module.GetTypes())
        {
            var owner = type;
            while (owner.DeclaringType is not null)
            {
                owner = owner.DeclaringType;
            }

            var writer = owner.Name.EndsWith("Editor", StringComparison.Ordinal) || owner.Name.EndsWith("ContainerAdmin", StringComparison.Ordinal);
            foreach (var method in type.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
                         .Where(i => i.OpCode == OpCodes.Call || i.OpCode == OpCodes.Callvirt)
                         .Select(i => i.Operand).OfType<MethodReference>())
            {
                if (method.DeclaringType.Name == helper && method.Name == "WriteAsync")
                {
                    found += writer ? 1 : 0;
                    if (!writer)
                    {
                        callers.Add($"{owner.FullName}: {method.Name}");
                    }
                }
                else if (method.DeclaringType.FullName == "System.Net.Http.HttpClient"
                         && method.Name is "PutAsync" or "DeleteAsync" or "PatchAsync" or "SendAsync" && owner.Name != helper)
                {
                    callers.Add($"{owner.FullName}: {method.Name}");
                }
            }
        }

        Assert.True(found >= minimum, $"Only {found} writes found in the writers.");
        Assert.Empty(callers);
    }

    /// <summary>The writes of an SDK are called only by the writers.</summary>
    [Theory]
    [InlineData("Connectors.DynamoDb", 7, "PutItemAsync,UpdateItemAsync,DeleteItemAsync,BatchWriteItemAsync,TransactWriteItemsAsync,CreateTableAsync,DeleteTableAsync,UpdateTableAsync,UpdateTimeToLiveAsync")]
    [InlineData("Connectors.CosmosDb", 8, "CreateDatabaseStreamAsync,DeleteStreamAsync,CreateContainerStreamAsync,DeleteContainerStreamAsync,CreateItemStreamAsync,ReplaceItemStreamAsync,DeleteItemStreamAsync,ReplaceContainerStreamAsync,ReplaceThroughputAsync,UpsertItemStreamAsync")]
    public void OnlyTheWriters_CallSdkWrites(string assembly, int minimum, string writes)
    {
        var names = writes.Split(',').ToHashSet(StringComparer.Ordinal);
        var path = All.Single(a => a.GetName().Name!.EndsWith(assembly, StringComparison.Ordinal)).Location;
        using var module = ModuleDefinition.ReadModule(path);
        var callers = new SortedSet<string>(StringComparer.Ordinal);
        var found = 0;
        foreach (var type in module.GetTypes())
        {
            var owner = type;
            while (owner.DeclaringType is not null)
            {
                owner = owner.DeclaringType;
            }

            var writer = owner.Name.EndsWith("Editor", StringComparison.Ordinal) || owner.Name.EndsWith("ContainerAdmin", StringComparison.Ordinal);
            foreach (var method in type.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
                         .Where(i => i.OpCode == OpCodes.Call || i.OpCode == OpCodes.Callvirt)
                         .Select(i => i.Operand).OfType<MethodReference>().Where(m => names.Contains(m.Name)))
            {
                found += writer ? 1 : 0;
                if (!writer)
                {
                    callers.Add($"{owner.FullName}: {method.Name}");
                }
            }
        }

        Assert.True(found >= minimum, $"Only {found} writes found in the writers.");
        Assert.Empty(callers);
    }
}
