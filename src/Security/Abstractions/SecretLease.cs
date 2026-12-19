namespace MyDataAdministrator.Security;

/// <summary>
/// Temporary access to a secret. The buffer is cleared on <see cref="Dispose"/>; keep the lease
/// for as short a time as possible and avoid converting it to <see cref="string"/>.
/// </summary>
public sealed class SecretLease : IDisposable
{
    private char[]? _buffer;

    /// <summary>Takes ownership of <paramref name="buffer"/>; it is cleared on dispose.</summary>
    public SecretLease(char[] buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        _buffer = buffer;
    }

    /// <summary>Whether the lease was disposed.</summary>
    public bool IsDisposed => _buffer is null;

    /// <summary>The secret characters.</summary>
    /// <exception cref="ObjectDisposedException">The lease was disposed.</exception>
    public ReadOnlyMemory<char> Value => _buffer ?? throw new ObjectDisposedException(nameof(SecretLease));

    /// <inheritdoc />
    public void Dispose()
    {
        if (_buffer is null)
        {
            return;
        }

        Array.Clear(_buffer);
        _buffer = null;
    }

    /// <summary>Never reveals the secret.</summary>
    public override string ToString() => "SecretLease(***)";
}
