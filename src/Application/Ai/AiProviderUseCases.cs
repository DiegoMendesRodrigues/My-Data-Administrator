using MyDataAdministrator.Application.Abstractions.Ai;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Ai;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.Application.Ai;

/// <summary>Configures providers (ADR-MDA-048). Keys go to the secret store, never to the database.</summary>
internal sealed class AiProviderUseCases(
    IAiProviderRepository providers,
    IAiProviderRegistry registry,
    IAiConsentRepository consents,
    AiSettingsStore settings,
    ISecretStore secrets,
    TimeProvider timeProvider,
    ILocalAiDetector detector) : IAiProviderUseCases
{
    public async Task<Result<IReadOnlyDictionary<string, bool>>> DetectLocalAsync(CancellationToken cancellationToken)
    {
        var listed = await providers.ListAsync(cancellationToken);
        var found = new Dictionary<string, bool>();
        foreach (var kind in new[] { AiProviderKinds.Ollama, AiProviderKinds.OpenAiLocal })
        {
            // The usual address and the ones the user configured for this kind.
            var addresses = (listed.IsSuccess ? listed.Value.Where(p => p.Kind == kind).Select(p => p.Endpoint) : [])
                .Append(AiProviderKinds.DefaultEndpoint(kind));
            found[kind] = false;
            foreach (var address in addresses)
            {
                if (Uri.TryCreate(address, UriKind.Absolute, out var uri) && await detector.IsAvailableAsync(kind, uri, cancellationToken))
                {
                    found[kind] = true;
                    break;
                }
            }
        }

        return found;
    }

    public async Task<Result<AiSettingsDto>> GetSettingsAsync(CancellationToken cancellationToken) => await settings.LoadAsync(cancellationToken);

    public async Task<Result<Unit>> SaveSettingsAsync(AiSettingsDto value, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(value);
        var saved = await settings.SaveAsync(value, cancellationToken);
        return saved.IsSuccess && !value.Enabled ? await consents.ClearAsync(cancellationToken) : saved;
    }

    public async Task<Result<IReadOnlyList<AiProviderDto>>> ListAsync(CancellationToken cancellationToken)
    {
        var listed = await providers.ListAsync(cancellationToken);
        return listed.IsFailure ? listed.Error! : listed.Value.Select(ToDto).ToArray();
    }

    public async Task<Result<AiProviderDto>> SaveAsync(SaveAiProviderRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (registry.Find(request.Kind) is null)
        {
            return Error.Validation("ai.kind_unknown", "The kind of provider is not known.");
        }

        var name = request.DisplayName?.Trim() ?? string.Empty;
        var model = request.Model?.Trim() ?? string.Empty;
        if (name.Length is 0 or > 80)
        {
            return Error.Validation("ai.name_invalid", "The name must have 1 to 80 characters.");
        }

        if (model.Length > 200)
        {
            return Error.Validation("ai.model_invalid", "The model name is too long.");
        }

        var endpoint = AiEndpointRules.Resolve(request.Kind, request.Endpoint);
        if (endpoint.IsFailure)
        {
            return endpoint.Error!;
        }

        StoredAiProvider? existing = null;
        if (request.Id is { } id)
        {
            var found = await providers.FindAsync(id, cancellationToken);
            if (found.IsFailure)
            {
                return found.Error!;
            }

            existing = found.Value;
            if (existing is null)
            {
                return Error.NotFound("ai.provider_not_found", "The provider no longer exists.");
            }
        }

        // The key of one server is never handed to another: changing kind or address drops it unless a new one is typed.
        var sameTarget = existing is not null && existing.Kind == request.Kind && existing.Endpoint == endpoint.Value.AbsoluteUri;
        var secret = sameTarget ? existing!.Secret : null;
        SecretReference? created = null;
        if (request.ApiKey is { Length: > 0 } key)
        {
            var stored = await secrets.StoreAsync(key.AsMemory(), cancellationToken);
            if (stored.IsFailure)
            {
                return stored.Error!;
            }

            secret = created = stored.Value;
        }
        else if (request.ApiKey is not null)
        {
            secret = null;
        }

        var now = timeProvider.GetUtcNow();
        var provider = new StoredAiProvider(
            existing?.Id ?? Guid.NewGuid(), request.Kind, name, endpoint.Value.AbsoluteUri, model, AiProviderKinds.IsRemote(request.Kind), secret, existing?.CreatedAtUtc ?? now, now);
        var saved = await providers.SaveAsync(provider, cancellationToken);
        if (saved.IsFailure)
        {
            if (created is not null)
            {
                await secrets.DeleteAsync(created, CancellationToken.None);
            }

            return saved.Error!;
        }

        if (existing?.Secret is { } old && old != secret)
        {
            await secrets.DeleteAsync(old, CancellationToken.None);
        }

        return ToDto(provider);
    }

    public async Task<Result<Unit>> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var found = await providers.FindAsync(id, cancellationToken);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var deleted = await providers.DeleteAsync(id, cancellationToken);
        if (deleted.IsSuccess && found.Value?.Secret is { } secret)
        {
            await secrets.DeleteAsync(secret, CancellationToken.None);
        }

        return deleted;
    }

    public async Task<Result<IReadOnlyList<string>>> ListLocalModelsAsync(string kind, string endpoint, CancellationToken cancellationToken)
    {
        if (!(await settings.LoadAsync(cancellationToken)).Enabled)
        {
            return AiErrors.Disabled;
        }

        if (AiProviderKinds.IsRemote(kind) || registry.Find(kind) is not { } provider)
        {
            return Error.Validation("ai.kind_unknown", "The kind of provider is not a local one.");
        }

        var address = AiEndpointRules.Resolve(kind, endpoint);
        return address.IsFailure
            ? address.Error!
            : await provider.ListModelsAsync(new AiEndpoint(address.Value, null), cancellationToken);
    }

    public async Task<Result<IReadOnlyList<string>>> ListModelsAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!(await settings.LoadAsync(cancellationToken)).Enabled)
        {
            return AiErrors.Disabled;
        }

        var found = await providers.FindAsync(id, cancellationToken);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        if (found.Value is not { } stored || registry.Find(stored.Kind) is not { } provider)
        {
            return Error.NotFound("ai.provider_not_found", "The provider no longer exists.");
        }

        string? apiKey = null;
        if (stored.Secret is { } reference)
        {
            var lease = await secrets.AcquireAsync(reference, cancellationToken);
            if (lease.IsFailure)
            {
                return lease.Error!;
            }

            using var held = lease.Value;
            apiKey = held.Value.ToString();
        }

        if (AiProviderKinds.IsRemote(stored.Kind) && string.IsNullOrEmpty(apiKey))
        {
            return AiErrors.KeyMissing;
        }

        var endpoint = AiEndpointRules.Resolve(stored.Kind, stored.Endpoint);
        return endpoint.IsFailure ? endpoint.Error! : await provider.ListModelsAsync(new AiEndpoint(endpoint.Value, apiKey), cancellationToken);
    }

    private static AiProviderDto ToDto(StoredAiProvider p) => new(p.Id, p.Kind, p.DisplayName, p.Endpoint, p.Model, p.IsRemote, p.Secret is not null);
}
