namespace MyDataAdministrator.Presentation.ViewModels.Infrastructure;

/// <summary>Facts about the running application shown to the user.</summary>
/// <param name="Version">Application version.</param>
/// <param name="DataDirectory">Folder of the local database and logs.</param>
public sealed record AppInfo(string Version, string DataDirectory);
