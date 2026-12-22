using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Ai;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Contracts.Ai;
using MyDataAdministrator.Application.Contracts.Monitoring;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.Application.Ai;

/// <summary>
/// The Context Broker (ADR-MDA-049): it decides what goes into a request, from the read-only use cases, shows it word for
/// word and only then sends it. The token binds the approval to that exact text.
/// </summary>
internal sealed class AiAssistantUseCases(
    IAiProviderRepository providers,
    IAiProviderRegistry registry,
    IAiConsentRepository consents,
    AiSettingsStore settingsStore,
    ISecretStore secrets,
    IConfirmationTokens tokens,
    ISqlLiteralMasker masker,
    ISqlCredentialDetector credentials,
    IStatementClassifier classifier,
    IStatementRiskAnalyzer risks,
    IReadSchemaUseCase readSchema,
    IQueryAnalysisUseCases analysis,
    IMonitoringUseCases monitoring,
    IMetricsUseCases metrics,
    AiPendingSends pending,
    AiRateLimiter limiter,
    IAuditRepository audit,
    AuditSettingsStore auditSettings,
    TimeProvider timeProvider) : IAiAssistantUseCases
{
    internal const int MaxInstruction = 8_000;

    public async Task<Result<AiPreviewDto>> PrepareAsync(AiContextRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var settings = await settingsStore.LoadAsync(cancellationToken);
        if (!settings.Enabled)
        {
            return AiErrors.Disabled;
        }

        var found = await providers.FindAsync(request.ProviderId, cancellationToken);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        if (found.Value is not { } provider)
        {
            return Error.NotFound("ai.provider_not_found", "The provider no longer exists.");
        }

        if (provider.Model.Length == 0)
        {
            return Error.Validation("ai.model_missing", "Choose a model for this provider.");
        }

        if (!AiPrompts.Knows(request.Task))
        {
            return Error.Validation("ai.task_unknown", "The task is not known.");
        }

        var targetDialect = request.Task == AiTasks.Convert ? request.TargetConnectorId : null;
        if (request.Task == AiTasks.Convert && string.IsNullOrWhiteSpace(targetDialect))
        {
            return Error.Validation("ai.target_missing", "Choose the dialect to convert to.");
        }

        var instruction = request.Instruction?.Trim() ?? string.Empty;
        if (instruction.Length > MaxInstruction)
        {
            return Error.Validation("ai.instruction_too_long", $"The request is longer than {MaxInstruction} characters.");
        }

        var originals = new Dictionary<string, string>(StringComparer.Ordinal);
        var context = new AiContextText(masker, request.ConnectorId, settings.MaskNames, originals);
        var blocks = new List<string>();

        var diagnose = request.Task == AiTasks.Diagnose;
        if (diagnose && request.Level != AiContextLevel.None && request.SessionId is { } diagnosed)
        {
            blocks.Add(AiContextText.Data("server", await AggregatesAsync(diagnosed, context, settings.MaskNames, cancellationToken)));
        }

        if (request.Task == AiTasks.Advise && request.Level != AiContextLevel.None && request.SessionId is { } advised)
        {
            // Index evidence is optional: a server that gives none is not a failure.
            var findings = await analysis.ListIndexFindingsAsync(advised, cancellationToken);
            if (findings.IsSuccess && findings.Value.Items.Count > 0)
            {
                blocks.Add(AiContextText.Data("index-findings", string.Join('\n', findings.Value.Items.Take(20).Select(f => JsonSerializer.Serialize(
                    new { f.Kind, name = context.Name(f.ObjectName), detail = settings.MaskNames ? null : f.Detail, f.Evidence })))));
            }
        }

        var withQuery = !diagnose && request.Level is AiContextLevel.StructureAndQuery or AiContextLevel.StructureAndPlan && !string.IsNullOrWhiteSpace(request.Query);
        if (withQuery)
        {
            if (credentials.MayContainCredentials(request.Query!))
            {
                return Error.Validation("ai.query_has_credentials", "The statement may carry a password or key, so it is not sent.");
            }

            var masked = context.Statement(request.Query!);
            if (masked.IsFailure)
            {
                return masked.Error!;
            }

            blocks.Add(AiContextText.Data("statement", masked.Value));
        }

        if (request.Level == AiContextLevel.StructureAndPlan && withQuery && request.SessionId is { } explained)
        {
            var plan = await analysis.ExplainAsync(new ExplainRequest(explained, request.Query!), cancellationToken);
            if (plan.IsFailure)
            {
                return plan.IsCancelled ? Result<AiPreviewDto>.Cancelled() : plan.Error!;
            }

            blocks.Add(AiContextText.Data("plan", string.Join('\n', plan.Value.Lines.Select(context.PlanLine))));
        }

        var truncated = false;
        if (!diagnose && request.Level != AiContextLevel.None && request.SessionId is { } sessionId)
        {
            var snapshot = await readSchema.ExecuteAsync(sessionId, null, cancellationToken);
            if (snapshot.IsCancelled)
            {
                return Result<AiPreviewDto>.Cancelled();
            }

            var chosen = request.Tables ?? [];
            if (snapshot.IsFailure && chosen.Count > 0)
            {
                return snapshot.Error!;
            }

            if (snapshot.IsSuccess)
            {
                // Whole tables only: a table that does not fit is left out, never cut in the middle.
                var used = blocks.Sum(b => b.Length) + instruction.Length;
                var tables = new List<string>();
                foreach (var table in Select(snapshot.Value, chosen, withQuery ? request.Query : null))
                {
                    var written = context.Table(table);
                    if (used + written.Length > settings.MaxContextCharacters)
                    {
                        truncated = true;
                        continue;
                    }

                    used += written.Length;
                    tables.Add(written);
                }

                if (tables.Count > 0)
                {
                    blocks.Insert(0, AiContextText.Data("tables", string.Join('\n', tables)));
                }
            }
        }

        var user = string.Join("\n\n", blocks.Prepend(instruction).Where(b => b.Length > 0));
        if (user.Length == 0)
        {
            return Error.Validation("ai.nothing_to_send", "Write a request or choose a statement.");
        }

        if (user.Length > settings.MaxContextCharacters + MaxInstruction)
        {
            return Error.Validation("ai.context_too_long", "The context is larger than the limit set in the AI page.");
        }

        var messages = new[]
        {
            new AiMessage(AiRoles.System, AiPrompts.System(request.Task, request.ConnectorId) + (targetDialect is null ? string.Empty : $"\nTarget dialect: {targetDialect}.")),
            new AiMessage(AiRoles.User, user),
        };
        var ticket = tokens.Issue(provider.Id, HashOf(provider, messages));
        pending.Add(ticket.Token, new PendingSend(targetDialect ?? request.ConnectorId, (int)request.Level, originals.Count, originals, timeProvider.GetUtcNow()));
        var characters = messages.Sum(m => m.Text.Length);
        var target = AiEndpointRules.Resolve(provider.Kind, provider.Endpoint);
        if (target.IsFailure)
        {
            return target.Error!;
        }

        var remote = AiProviderKinds.IsRemote(provider.Kind);
        var estimatedTokens = (characters + 3) / 4;
        return new AiPreviewDto(
            provider.Id, provider.DisplayName, target.Value.Authority, remote,
            remote && !await HasConsentAsync(provider, cancellationToken), provider.Model, messages,
            characters, estimatedTokens, originals.Count, settings.MaskNames, truncated, ticket.Token,
            AiModelCatalog.Estimate(provider.Kind, provider.Model, estimatedTokens));
    }

    // Only counts and measurements. Who is connected, from where and what they run never leaves.
    private async Task<string> AggregatesAsync(Guid sessionId, AiContextText context, bool maskNames, CancellationToken cancellationToken)
    {
        var lines = new List<string>();
        var sessions = await monitoring.ListSessionsAsync(sessionId, cancellationToken);
        if (sessions.IsSuccess)
        {
            var all = sessions.Value.Sessions;
            lines.Add(JsonSerializer.Serialize(new
            {
                sessions = all.Count,
                byState = all.GroupBy(s => s.State ?? "unknown").ToDictionary(g => g.Key, g => g.Count()),
                byWait = all.Where(s => s.WaitEvent is not null).GroupBy(s => s.WaitEvent!).ToDictionary(g => g.Key, g => g.Count()),
                longestSeconds = all.Max(s => s.DurationSeconds),
            }));
        }

        var locks = await monitoring.ListLocksAsync(sessionId, cancellationToken);
        if (locks.IsSuccess)
        {
            lines.Add(JsonSerializer.Serialize(new { waits = locks.Value.Locks.Count, longestWaitSeconds = locks.Value.Locks.Max(l => l.WaitSeconds) }));
        }

        var report = await metrics.GetReportAsync(sessionId, TimeSpan.FromHours(1), cancellationToken);
        if (report.IsSuccess)
        {
            lines.AddRange(report.Value.Series.Select(s => JsonSerializer.Serialize(new { s.Metric, s.Unit, s.Latest, changeInLastHour = s.Change })));
        }

        var findings = await analysis.ListIndexFindingsAsync(sessionId, cancellationToken);
        if (findings.IsSuccess)
        {
            lines.AddRange(findings.Value.Items.Take(10).Select(f => JsonSerializer.Serialize(
                new { f.Kind, name = context.Name(f.ObjectName), detail = maskNames ? null : f.Detail, f.Evidence })));
        }

        return lines.Count == 0 ? "(the server gave no numbers)" : string.Join('\n', lines);
    }

    public async Task<Result<Unit>> GrantConsentAsync(Guid providerId, CancellationToken cancellationToken)
    {
        if (!(await settingsStore.LoadAsync(cancellationToken)).Enabled)
        {
            return AiErrors.Disabled;
        }

        var found = await providers.FindAsync(providerId, cancellationToken);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        return found.Value is { } provider
            ? await consents.SaveAsync(new AiConsent(provider.Id, TargetHash(provider), timeProvider.GetUtcNow()), cancellationToken)
            : Error.NotFound("ai.provider_not_found", "The provider no longer exists.");
    }

    public async Task<Result<AiAnswerDto>> SendAsync(AiSendRequest request, IAiTextSink? sink, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!(await settingsStore.LoadAsync(cancellationToken)).Enabled)
        {
            return AiErrors.Disabled;
        }

        var found = await providers.FindAsync(request.ProviderId, cancellationToken);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        if (found.Value is not { } provider || registry.Find(provider.Kind) is not { } adapter)
        {
            return Error.NotFound("ai.provider_not_found", "The provider no longer exists.");
        }

        var endpoint = AiEndpointRules.Resolve(provider.Kind, provider.Endpoint);
        if (endpoint.IsFailure)
        {
            return endpoint.Error!;
        }

        var remote = AiProviderKinds.IsRemote(provider.Kind);
        if (remote && !await HasConsentAsync(provider, cancellationToken))
        {
            return Error.Forbidden("ai.consent_required", "Authorize this provider before sending.");
        }

        string? apiKey = null;
        if (provider.Secret is { } reference)
        {
            var lease = await secrets.AcquireAsync(reference, cancellationToken);
            if (lease.IsFailure)
            {
                return lease.Error!;
            }

            using var held = lease.Value;
            apiKey = held.Value.ToString();
        }

        if (remote && string.IsNullOrEmpty(apiKey))
        {
            return AiErrors.KeyMissing;
        }

        if (!limiter.TryAcquire(provider.Id))
        {
            return AiErrors.TooManyRequests;
        }

        var hash = HashOf(provider, request.Messages);
        if (!tokens.TryConsume(request.Token, provider.Id, hash) || pending.Take(request.Token) is not { } approved)
        {
            return Error.Forbidden("ai.preview_required", "What would be sent changed or the approval expired; review the preview again.");
        }

        var completion = await adapter.CompleteAsync(
            new AiChatRequest(new AiEndpoint(endpoint.Value, apiKey), provider.Model, request.Messages), sink, cancellationToken);
        await AuditAsync(provider, approved, request.Messages.Sum(m => m.Text.Length), hash, completion.Error);
        if (completion.IsFailure)
        {
            return completion.IsCancelled ? Result<AiAnswerDto>.Cancelled() : completion.Error!;
        }

        var answer = Restore(completion.Value.Text, approved.Originals);
        return new AiAnswerDto(answer, provider.Model, [.. CodeBlocks(answer).Select(sql => new AiCodeBlockDto(sql, RiskOf(approved.ConnectorId, sql)))]);
    }

    internal static string Restore(string answer, IReadOnlyDictionary<string, string> originals)
    {
        // Only an exact marker is replaced; anything the model changed stays visible as it wrote it.
        var text = new StringBuilder(answer);
        foreach (var pair in originals)
        {
            text.Replace(pair.Key, pair.Value);
        }

        return text.ToString();
    }

    /// <summary>The fenced blocks of an answer that are SQL (marked sql, or unmarked).</summary>
    internal static IEnumerable<string> CodeBlocks(string answer)
    {
        var parts = answer.Split("```");
        for (var i = 1; i < parts.Length; i += 2)
        {
            var end = parts[i].IndexOf('\n');
            var language = end < 0 ? string.Empty : parts[i][..end].Trim();
            var body = (end < 0 ? parts[i] : parts[i][(end + 1)..]).Trim();
            if (body.Length > 0 && (language.Length == 0 || language.EndsWith("sql", StringComparison.OrdinalIgnoreCase)))
            {
                yield return body;
            }
        }
    }

    private string RiskOf(string connectorId, string sql)
    {
        if (risks.Analyze(connectorId, sql).Risk == StatementRisk.Destructive)
        {
            return AiRisks.Destructive;
        }

        return classifier.Classify(connectorId, sql) switch
        {
            StatementIntent.Read => AiRisks.Read,
            StatementIntent.Unknown => AiRisks.Unknown,
            _ => AiRisks.Changes,
        };
    }

    private static IEnumerable<SchemaTable> Select(SchemaSnapshot snapshot, IReadOnlyList<string> chosen, string? query)
    {
        var names = chosen.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var words = query is null
            ? []
            : query.Split([' ', '\t', '\r', '\n', '.', ',', '(', ')', ';', '"', '`', '[', ']'], StringSplitOptions.RemoveEmptyEntries)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return snapshot.Tables.Where(t => names.Contains(t.Name) || (t.Schema is not null && names.Contains($"{t.Schema}.{t.Name}")) || words.Contains(t.Name));
    }

    private async Task<bool> HasConsentAsync(StoredAiProvider provider, CancellationToken cancellationToken)
    {
        var consent = await consents.FindAsync(provider.Id, cancellationToken);
        return consent.IsSuccess && consent.Value?.EndpointHash == TargetHash(provider);
    }

    private static string TargetHash(StoredAiProvider provider) => Sha256($"{provider.Kind}\n{provider.Endpoint}");

    private static string HashOf(StoredAiProvider provider, IReadOnlyList<AiMessage> messages)
    {
        // Lengths keep two different lists from producing the same text.
        var text = new StringBuilder().Append(TargetHash(provider)).Append('\n').Append(provider.Model).Append('\n');
        foreach (var message in messages)
        {
            text.Append(message.Role).Append(':').Append(message.Text.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(message.Text);
        }

        return Sha256(text.ToString());
    }

    private static string Sha256(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    // Facts only: never the prompt, the answer or object names.
    private async Task AuditAsync(StoredAiProvider provider, PendingSend approved, int characters, string hash, Error? error)
    {
        var settings = await auditSettings.LoadAsync(CancellationToken.None);
        if (!settings.Enabled)
        {
            return;
        }

        var details = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["provider"] = provider.Kind,
            ["model"] = provider.Model,
            ["remote"] = AiProviderKinds.IsRemote(provider.Kind),
            ["contextLevel"] = ((AiContextLevel)approved.Level).ToString(),
            ["characters"] = characters,
            ["maskedValues"] = approved.MaskedValues,
            ["sqlHash"] = hash,
            ["errorCode"] = error?.Code,
        });
        var outcome = error is null ? AuditOutcome.Succeeded : error.Category == ErrorCategory.Cancellation ? AuditOutcome.Cancelled : AuditOutcome.Failed;
        await audit.AddAsync(
            new AuditEvent(Guid.NewGuid(), (ConnectionId?)null, "ai.send", provider.Kind, outcome, timeProvider.GetUtcNow(), Guid.NewGuid(), details),
            CancellationToken.None);
    }
}
