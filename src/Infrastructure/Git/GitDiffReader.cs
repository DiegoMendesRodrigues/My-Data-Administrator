using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using MyDataAdministrator.Application.Contracts.Git;

namespace MyDataAdministrator.Infrastructure.Git;

/// <summary>
/// Reads the output of <c>git diff</c> or <c>git log -p</c> as it arrives, whatever its size, and hands over each added line. Only one
/// line is in memory at a time; the rest of a line longer than <see cref="LineLimit"/> is reported as not read.
/// </summary>
internal sealed class GitDiffReader(Action<GitAddedLine> added, int lineLimit = GitDiffReader.LineLimit) : IDisposable
{
    /// <summary>Longest line that is read whole, in characters.</summary>
    public const int LineLimit = 16 * 1024 * 1024;

    private readonly Decoder _decoder = Encoding.UTF8.GetDecoder();
    private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    private readonly HashSet<string> _files = new(StringComparer.Ordinal);
    private readonly HashSet<string> _notRead = new(StringComparer.Ordinal);
    private readonly StringBuilder _line = new();
    private char[] _characters = [];
    private string _path = string.Empty;
    private int _number;
    private int _commits;
    private bool _header = true;
    private bool _message;
    private bool _cut;

    public void Read(ReadOnlySpan<byte> bytes)
    {
        _hash.AppendData(bytes);
        Decode(bytes, flush: false);
    }

    public GitOutgoingDto Finish()
    {
        Decode([], flush: true);
        if (_line.Length > 0)
        {
            EndLine();
        }

        // The full object names of the diff stand for every content, binary files included.
        return new GitOutgoingDto([.. _files], [.. _notRead], _commits, Convert.ToHexString(_hash.GetHashAndReset()));
    }

    public void Dispose() => _hash.Dispose();

    private void Decode(ReadOnlySpan<byte> bytes, bool flush)
    {
        var needed = _decoder.GetCharCount(bytes, flush);
        if (_characters.Length < needed)
        {
            _characters = new char[needed];
        }

        var rest = _characters.AsSpan(0, _decoder.GetChars(bytes, _characters, flush));
        for (var end = rest.IndexOf('\n'); end >= 0; end = rest.IndexOf('\n'))
        {
            Append(rest[..end]);
            EndLine();
            rest = rest[(end + 1)..];
        }

        Append(rest);
    }

    private void Append(ReadOnlySpan<char> text)
    {
        var room = lineLimit - _line.Length;
        _cut |= text.Length > room;
        _line.Append(text[..Math.Min(text.Length, room)]);
    }

    private void EndLine()
    {
        var line = _line.ToString().TrimEnd('\r');
        _line.Clear();
        Interpret(line);
        if (_cut)
        {
            _notRead.Add(_message ? GitAddedLine.Message : _path);
            _cut = false;
        }
    }

    private void Interpret(string line)
    {
        if (line.StartsWith("commit:", StringComparison.Ordinal))
        {
            _commits++;
            (_message, _number) = (true, 1);
        }
        else if (line.StartsWith("diff --git ", StringComparison.Ordinal))
        {
            var at = line.LastIndexOf(" b/", StringComparison.Ordinal);
            _path = at < 0 ? line : line[(at + 3)..].TrimEnd('"');
            _files.Add(_path);
            (_header, _message) = (true, false);
        }
        else if (_message)
        {
            if (line.Length > 1)
            {
                added(new GitAddedLine(GitAddedLine.Message, _number, line[1..]));
            }

            _number++;
        }
        else if (line.StartsWith("Binary files ", StringComparison.Ordinal))
        {
            _notRead.Add(_path);
        }
        else if (line.StartsWith("@@ ", StringComparison.Ordinal))
        {
            var plus = line.IndexOf('+', StringComparison.Ordinal);
            var end = line.AsSpan(plus + 1).IndexOfAny(',', ' ');
            _number = int.Parse(line.AsSpan(plus + 1, end), CultureInfo.InvariantCulture);
            _header = false;
        }
        else if (!_header && line.StartsWith('+'))
        {
            added(new GitAddedLine(_path, _number++, line[1..]));
        }
    }
}
