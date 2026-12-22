using System.Data.Common;

namespace MyDataAdministrator.Connectors.Isolation;

/// <summary>Why a remote call failed: the driver in the host, or the host itself.</summary>
public enum RemoteFailureKind
{
    /// <summary>The driver reported an error (SQLSTATE and native code in the exception).</summary>
    Driver,

    /// <summary>The host process could not be started or did not answer the handshake.</summary>
    HostStartFailed,

    /// <summary>The host process ended during the call (crash of the native library, killed).</summary>
    HostCrashed,

    /// <summary>The host stopped sending heartbeats and was killed.</summary>
    HostUnresponsive,

    /// <summary>The host did not obey a cancellation in time and was killed.</summary>
    CancelTimeout,

    /// <summary>The native client library the host needs is not installed or not found.</summary>
    ClientLibraryMissing,

    /// <summary>The host sent something that is not part of the protocol.</summary>
    Protocol,
}

/// <summary>An error that crossed from the host to the parent. Carries no SQL text or values.</summary>
public sealed class RemoteDbException : DbException
{
    /// <summary>Creates the exception.</summary>
    public RemoteDbException(RemoteFailureKind kind, string message, string? sqlState = null, int nativeCode = 0)
        : base(message, nativeCode)
    {
        Kind = kind;
        SqlStateValue = sqlState;
    }

    /// <summary>The failure class.</summary>
    public RemoteFailureKind Kind { get; }

    /// <summary>The SQLSTATE the driver reported, when any.</summary>
    public string? SqlStateValue { get; }

    /// <inheritdoc />
    public override string? SqlState => SqlStateValue;
}
