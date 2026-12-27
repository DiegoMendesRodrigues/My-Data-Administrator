using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.Presentation.Resources;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

/// <summary>
/// The question shown before a risky command runs (ADR-MDA-015, RF-MDA-014): what it does, to which target, in
/// which environment. One level only: the user confirms or cancels, nothing is typed.
/// </summary>
public sealed class ConfirmationPromptViewModel : ViewModelBase
{
    private readonly ConfirmationRequestDto _request;

    private readonly string? _confirmText;

    private readonly string? _question;

    internal ConfirmationPromptViewModel(ConfirmationRequestDto request, string? confirmText = null, string? question = null)
    {
        _question = question;
        _request = request;
        _confirmText = confirmText;
    }

    /// <summary>Single-use token to send back.</summary>
    internal string Token => _request.Token;

    /// <summary>What the command does and where.</summary>
    public string Message
    {
        get
        {
            var what = _question ?? (_request.Destructive
                ? Strings.ConfirmDestructive
                : _request.Intent switch
                {
                    "Write" => Strings.ConfirmWrite,
                    "SchemaChange" => Strings.ConfirmSchema,
                    "Administrative" => Strings.ConfirmAdministrative,
                    _ => Strings.ConfirmUnknown,
                });
            var parts = new List<string> { what };
            if (_request.Target is { Length: > 0 } target)
            {
                parts.Add(Strings.Format(Strings.ConfirmTarget, target));
            }

            if (_request.ImplicitCommit)
            {
                parts.Add(Strings.ConfirmImplicitCommit);
            }

            if (_request.Production)
            {
                parts.Add(Strings.ConfirmProduction);
            }

            return string.Join(' ', parts);
        }
    }

    /// <summary>Label.</summary>
    public string ConfirmText => _confirmText ?? Strings.ConfirmRun;

    /// <summary>Label.</summary>
    public string CancelText => Strings.ConfirmCancel;
}
