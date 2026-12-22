namespace MyDataAdministrator.Presentation.ViewModels.Assistant;

/// <summary>What the assistant panel may know and do with the editor: read text and add text. It cannot run anything.</summary>
public interface IAiEditorContext
{
    /// <summary>Connector of the session, which gives the dialect.</summary>
    string ConnectorId { get; }

    /// <summary>The open session.</summary>
    Guid SessionId { get; }

    /// <summary>The selection, or the whole active tab.</summary>
    string CurrentSql();

    /// <summary>Name of the object selected in the explorer.</summary>
    string? SelectedObjectName();

    /// <summary>Adds text at the end of the active tab; false while a statement runs.</summary>
    bool Insert(string sql);
}
