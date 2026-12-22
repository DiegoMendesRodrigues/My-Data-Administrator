using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Ai;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;

namespace MyDataAdministrator.Presentation.ViewModels.Pages;

/// <summary>The AI page (RF-MDA-062, ADR-MDA-048): turn AI on and configure where it runs.</summary>
public sealed partial class AiViewModel(IUseCaseRunner useCases) : PageViewModel
{
    /// <inheritdoc />
    public override string Title => Strings.NavAi;

    /// <summary>The kinds of provider.</summary>
    public IReadOnlyList<ChoiceItem> Kinds { get; } =

    [
        new(AiProviderKinds.Ollama, Strings.AiKindOllama), new(AiProviderKinds.OpenAiLocal, Strings.AiKindOpenAiLocal),
        new(AiProviderKinds.Anthropic, Strings.AiKindAnthropic), new(AiProviderKinds.OpenAi, Strings.AiKindOpenAi),
    ];

    /// <summary>Whether the address can be typed: remote providers have a fixed one.</summary>
    public bool CanEditEndpoint => SelectedKind is null || !AiProviderKinds.IsRemote(SelectedKind.Value);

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
    [NotifyPropertyChangedFor(nameof(CanEditEndpoint))]
    private ChoiceItem? _selectedKind;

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
    }

    [RelayCommand]
    private async Task SaveSettingsAsync()
    {
        if (!int.TryParse(MaxCharactersText, NumberStyles.None, CultureInfo.InvariantCulture, out var max))
        {
            Status = Strings.AiInvalidLimit;
            return;
        }

        var settings = new AiSettingsDto(Enabled, MaskNames, max);
        var saved = await useCases.RunAsync<IAiProviderUseCases, Result<Unit>>(u => u.SaveSettingsAsync(settings, CancellationToken.None));
        Status = saved.IsFailure ? saved.Error!.Message : Strings.AiSaved;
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
            Status = saved.Error!.Message;
            return;
        }

        await ReloadProvidersAsync(saved.Value.Id);
        Status = Strings.AiSaved;
    }

    private bool HasSelection => SelectedProvider is not null;

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task DeleteAsync()
    {
        var id = SelectedProvider!.Id;
        var deleted = await useCases.RunAsync<IAiProviderUseCases, Result<Unit>>(u => u.DeleteAsync(id, CancellationToken.None));
        Status = deleted.IsFailure ? deleted.Error!.Message : Strings.AiDeleted;
        New();
        await ReloadProvidersAsync(null);
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task TestAsync()
    {
        var id = SelectedProvider!.Id;
        Status = Strings.AiTesting;
        Models.Clear();
        var listed = await useCases.RunAsync<IAiProviderUseCases, Result<IReadOnlyList<string>>>(u => u.ListModelsAsync(id, CancellationToken.None));
        if (listed.IsFailure)
        {
            Status = listed.Error!.Message;
            return;
        }

        foreach (var model in listed.Value)
        {
            Models.Add(model);
        }

        Status = string.Format(CultureInfo.CurrentCulture, Strings.AiConnected, listed.Value.Count);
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
            Status = listed.Error!.Message;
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
