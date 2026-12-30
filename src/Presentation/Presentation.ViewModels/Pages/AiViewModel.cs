using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Ai;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Services;

namespace MyDataAdministrator.Presentation.ViewModels.Pages;

/// <summary>The AI page (RF-MDA-062, ADR-MDA-048): turn AI on and configure where it runs.</summary>
public sealed partial class AiViewModel(IUseCaseRunner useCases) : PageViewModel
{
    /// <inheritdoc />
    public override string Title => Strings.NavAi;

    /// <summary>The kinds of provider.</summary>
    public IReadOnlyList<AiKindChoice> Kinds { get; } =

    [
        new AiKindChoice(AiProviderKinds.Ollama, Strings.AiKindOllama), new AiKindChoice(AiProviderKinds.OpenAiLocal, Strings.AiKindOpenAiLocal),
        new AiKindChoice(AiProviderKinds.Anthropic, Strings.AiKindAnthropic), new AiKindChoice(AiProviderKinds.OpenAi, Strings.AiKindOpenAi),
        new AiKindChoice(AiProviderKinds.DeepSeek, Strings.AiKindDeepSeek), new AiKindChoice(AiProviderKinds.Gemini, Strings.AiKindGemini),
        new AiKindChoice(AiProviderKinds.Mistral, Strings.AiKindMistral),
    ];

    /// <summary>Whether the address can be typed: remote providers have a fixed one.</summary>
    public bool CanEditEndpoint => SelectedKind is null || !AiProviderKinds.IsRemote(SelectedKind.Value);

    /// <summary>The address used when the field is empty; for a remote service, the only one.</summary>
    public string EndpointHint => AiProviderKinds.DefaultEndpoint(SelectedKind?.Value ?? AiProviderKinds.Ollama);

    /// <summary>Why the address cannot be typed.</summary>
    public string EndpointNote => CanEditEndpoint ? Strings.AiEndpointLocalNote : Strings.AiEndpointFixedNote;

    /// <summary>Configured providers.</summary>
    public ObservableCollection<AiProviderDto> Providers { get; } = [];

    /// <summary>Models the server offers.</summary>
    public ObservableCollection<string> Models { get; } = [];

    /// <summary>Whether AI is on.</summary>
    [ObservableProperty]
    private bool _enabled;

    /// <summary>Whether object names are masked.</summary>
    [ObservableProperty]
    private bool _maskNames;

    /// <summary>Limit of the context, as typed.</summary>
    [ObservableProperty]
    private string _maxCharactersText = AiSettingsDto.Default.MaxContextCharacters.ToString(CultureInfo.InvariantCulture);

    /// <summary>The provider being edited.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand), nameof(TestCommand))]
    private AiProviderDto? _selectedProvider;

    /// <summary>Kind of the form.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEditEndpoint), nameof(EndpointHint), nameof(EndpointNote))]
    [NotifyCanExecuteChangedFor(nameof(TestCommand))]
    private AiKindChoice? _selectedKind;

    /// <summary>Name of the form.</summary>
    [ObservableProperty]
    private string _name = string.Empty;

    /// <summary>Address of the form.</summary>
    [ObservableProperty]
    private string _endpoint = string.Empty;

    /// <summary>Model of the form.</summary>
    [ObservableProperty]
    private string _model = string.Empty;

    /// <summary>Key typed; never read back.</summary>
    [ObservableProperty]
    private string _apiKey = string.Empty;

    /// <summary>A model picked from the list.</summary>
    [ObservableProperty]
    private string? _pickedModel;

    /// <summary>The message about the last action.</summary>
    [ObservableProperty]
    private string? _status;

    partial void OnSelectedKindChanged(AiKindChoice? value)
    {
        if (!CanEditEndpoint)
        {
            Endpoint = string.Empty;
        }

        Models.Clear();
        if (_loaded && SelectedProvider is null)
        {
            _ = LoadLocalModelsAsync();
        }
    }

    private bool _loaded;

    // A saved provider needs its key and address; a local server can be asked before anything is saved.
    private bool CanTest => SelectedProvider is not null || SelectedKind is { IsRemote: false };

    /// <summary>Fills the list with the models of the local server of the form, and says why when there are none.</summary>
    private async Task LoadLocalModelsAsync()
    {
        if (SelectedKind is not { IsRemote: false } kind)
        {
            return;
        }

        var endpoint = Endpoint;
        var listed = await useCases.RunAsync<IAiProviderUseCases, Result<IReadOnlyList<string>>>(
            u => u.ListLocalModelsAsync(kind.Value, endpoint, CancellationToken.None));
        if (kind != SelectedKind || endpoint != Endpoint)
        {
            return; // The form changed meanwhile.
        }

        Show(listed, kind);
    }

    private bool Show(Result<IReadOnlyList<string>> listed, AiKindChoice? kind)
    {
        Models.Clear();
        if (listed.IsFailure)
        {
            // Installed but stopped is the common case, and "no connection" alone does not say what to do.
            Status = kind is { Value: AiProviderKinds.Ollama, IsFound: true } && listed.Error!.Code != "ai.disabled"
                ? Strings.AiOllamaStopped
                : Messages.Translate(listed.Error!.Message);
            return false;
        }

        foreach (var model in listed.Value)
        {
            Models.Add(model);
        }

        Status = string.Format(CultureInfo.CurrentCulture, Strings.AiConnected, listed.Value.Count);
        return true;
    }

    /// <summary>Loads the preferences and providers.</summary>
    public async Task LoadAsync()
    {
        SelectedKind ??= Kinds[0];
        var settings = await useCases.RunAsync<IAiProviderUseCases, Result<AiSettingsDto>>(u => u.GetSettingsAsync(CancellationToken.None));
        if (settings.IsSuccess)
        {
            Enabled = settings.Value.Enabled;
            MaskNames = settings.Value.MaskNames;
            MaxCharactersText = settings.Value.MaxContextCharacters.ToString(CultureInfo.InvariantCulture);
        }

        await ReloadProvidersAsync(SelectedProvider?.Id);

        var found = await useCases.RunAsync<IAiProviderUseCases, Result<IReadOnlyDictionary<string, bool>>>(u => u.DetectLocalAsync(CancellationToken.None));
        if (found.IsSuccess)
        {
            foreach (var kind in Kinds)
            {
                kind.IsAvailable = found.Value.TryGetValue(kind.Value, out var here) ? here : null;
            }
        }

        _loaded = true;
        if (Models.Count == 0)
        {
            await LoadLocalModelsAsync();
        }
    }

    [RelayCommand]
    private async Task SaveSettingsAsync()
    {
        if (!int.TryParse(MaxCharactersText, NumberStyles.None, CultureInfo.InvariantCulture, out var max))
        {
            Status = Strings.AiInvalidLimit;
            UserNotices.Post(true, Status);
            return;
        }

        var settings = new AiSettingsDto(Enabled, MaskNames, max);
        var saved = await useCases.RunAsync<IAiProviderUseCases, Result<Unit>>(u => u.SaveSettingsAsync(settings, CancellationToken.None));
        Status = saved.IsFailure ? Messages.Translate(saved.Error!.Message) : Strings.AiSaved;
        UserNotices.Post(saved.IsFailure, Status);
        if (saved.IsSuccess && Enabled)
        {
            await LoadLocalModelsAsync();
        }
    }

    [RelayCommand]
    private void New()
    {
        SelectedProvider = null;
        Name = Endpoint = Model = ApiKey = string.Empty;
        SelectedKind = Kinds[0];
        Models.Clear();
    }

    [RelayCommand]
    private async Task SaveProviderAsync()
    {
        var request = new SaveAiProviderRequest(
            SelectedProvider?.Id, SelectedKind?.Value ?? AiProviderKinds.Ollama, Name, Endpoint, Model, ApiKey.Length > 0 ? ApiKey : null);
        var saved = await useCases.RunAsync<IAiProviderUseCases, Result<AiProviderDto>>(u => u.SaveAsync(request, CancellationToken.None));
        ApiKey = string.Empty;
        if (saved.IsFailure)
        {
            Status = Messages.Translate(saved.Error!.Message);
            UserNotices.Post(true, Status);
            return;
        }

        await ReloadProvidersAsync(saved.Value.Id);
        Status = Strings.AiSaved;
        UserNotices.Post(false, Status);
    }

    private bool HasSelection => SelectedProvider is not null;

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task DeleteAsync()
    {
        var id = SelectedProvider!.Id;
        var deleted = await useCases.RunAsync<IAiProviderUseCases, Result<Unit>>(u => u.DeleteAsync(id, CancellationToken.None));
        Status = deleted.IsFailure ? Messages.Translate(deleted.Error!.Message) : Strings.AiDeleted;
        UserNotices.Post(deleted.IsFailure, Status);
        New();
        await ReloadProvidersAsync(null);
    }

    [RelayCommand(CanExecute = nameof(CanTest))]
    private async Task TestAsync()
    {
        var kind = SelectedKind;
        Status = Strings.AiTesting;
        Models.Clear();
        if (SelectedProvider?.Id is not { } id)
        {
            await LoadLocalModelsAsync();
        }
        else if (!Show(await useCases.RunAsync<IAiProviderUseCases, Result<IReadOnlyList<string>>>(u => u.ListModelsAsync(id, CancellationToken.None)), kind))
        {
            UserNotices.Post(true, Status);
            return;
        }

        UserNotices.Post(Models.Count == 0, Status ?? string.Empty);
    }

    partial void OnSelectedProviderChanged(AiProviderDto? value)
    {
        if (value is null)
        {
            return;
        }

        SelectedKind = Kinds.FirstOrDefault(k => k.Value == value.Kind) ?? Kinds[0];
        Name = value.DisplayName;
        Endpoint = value.Endpoint;
        Model = value.Model;
        ApiKey = string.Empty;
        Models.Clear();
        if (SelectedKind is { IsRemote: false })
        {
            _ = LoadLocalModelsAsync();
        }
    }

    partial void OnPickedModelChanged(string? value)
    {
        if (value is not null)
        {
            Model = value;
        }
    }

    private async Task ReloadProvidersAsync(Guid? select)
    {
        var listed = await useCases.RunAsync<IAiProviderUseCases, Result<IReadOnlyList<AiProviderDto>>>(u => u.ListAsync(CancellationToken.None));
        if (listed.IsFailure)
        {
            Status = Messages.Translate(listed.Error!.Message);
            UserNotices.Post(true, Status);
            return;
        }

        Providers.Clear();
        foreach (var provider in listed.Value)
        {
            Providers.Add(provider);
        }

        SelectedProvider = Providers.FirstOrDefault(p => p.Id == select);
    }
}
