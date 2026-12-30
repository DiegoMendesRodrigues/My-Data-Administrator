namespace MyDataAdministrator.Presentation.ViewModels.Manual;

/// <summary>What a block of the manual is.</summary>
public enum ManualBlockKind
{
    /// <summary>A heading of a chapter or section.</summary>
    Heading,

    /// <summary>A paragraph.</summary>
    Paragraph,

    /// <summary>A list with bullets.</summary>
    Bullets,

    /// <summary>A numbered list.</summary>
    Numbers,

    /// <summary>A block of code, shown as typed.</summary>
    Code,

    /// <summary>A note.</summary>
    Note,

    /// <summary>A screenshot with its caption.</summary>
    Image,
}

/// <summary>A piece of text with one style.</summary>
/// <param name="Text">The text.</param>
/// <param name="Bold">Name of a menu, button or option.</param>
/// <param name="Italic">Emphasis.</param>
/// <param name="Code">Text to type.</param>
/// <param name="Link">Identifier of the section it opens, or <c>null</c>.</param>
public sealed record ManualRun(string Text, bool Bold = false, bool Italic = false, bool Code = false, string? Link = null);

/// <summary>A text the reader sees as one piece: a heading, a paragraph, an item of a list, a caption. The search works on these.</summary>
/// <param name="Index">Position in the whole manual.</param>
/// <param name="Runs">The styled pieces.</param>
public sealed record ManualSegment(int Index, IReadOnlyList<ManualRun> Runs)
{
    /// <summary>The text without styles.</summary>
    public string Text { get; } = string.Concat(Runs.Select(r => r.Text));
}

/// <summary>A block of a section.</summary>
/// <param name="Kind">What it is.</param>
/// <param name="Segments">Its texts, one for each item of a list.</param>
/// <param name="Shot">Identifier of the screenshot of an image.</param>
public sealed record ManualBlock(ManualBlockKind Kind, IReadOnlyList<ManualSegment> Segments, string? Shot = null);

/// <summary>A chapter (level 1) or a section of it.</summary>
/// <param name="Id">Identifier, the same in every language.</param>
/// <param name="Level">1 for a chapter, 2 or 3 for its sections.</param>
/// <param name="Title">The heading.</param>
/// <param name="Blocks">The heading first, then the content.</param>
/// <param name="Covers">Identifiers of the functions of the application explained here.</param>
public sealed record ManualSection(string Id, int Level, string Title, IReadOnlyList<ManualBlock> Blocks, IReadOnlyList<string> Covers);

/// <summary>A chapter with its sections.</summary>
/// <param name="Number">Number shown in the contents; 0 for the introduction.</param>
/// <param name="Sections">The chapter heading and its sections, in order.</param>
public sealed record ManualChapter(int Number, IReadOnlyList<ManualSection> Sections);

/// <summary>The whole manual in one language.</summary>
/// <param name="Chapters">In reading order.</param>
public sealed record ManualDocument(IReadOnlyList<ManualChapter> Chapters);
