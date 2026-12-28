using System.Net.Sockets;
using MyDataAdministrator.BuildingBlocks;
using Renci.SshNet.Common;

namespace MyDataAdministrator.Infrastructure.Networking;

/// <summary>Safe errors of the tunnel: the code and a fixed message, never the library text.</summary>
internal static class SshErrors
{
    public static Error ConnectFailed { get; } = new("ssh.connect_failed", "The SSH server could not be reached.", ErrorCategory.Network);

    public static Error AuthFailed { get; } = new("ssh.auth_failed", "The SSH server refused the credentials.", ErrorCategory.Authentication);

    public static Error HostKeyChanged { get; } = new("ssh.host_key_changed", "The key of the SSH server is not the trusted one.", ErrorCategory.Network);

    public static Error PasswordRequired { get; } = Error.Validation("ssh.password_required", "The SSH password is required.");

    public static Error KeyFileInvalid { get; } = Error.Validation("ssh.key_file_invalid", "The private key file could not be read.");

    public static Error KeyFileExposed { get; } = Error.Validation("ssh.key_file_exposed", "Other users of this computer can read the private key file.");

    public static Error PassphraseInvalid { get; } = new("ssh.key_passphrase_invalid", "The passphrase does not open the private key.", ErrorCategory.Authentication);

    public static Error AlgorithmUnsupported { get; } = new(
        "ssh.algorithm_unsupported", "The SSH server only offers algorithms considered weak.", ErrorCategory.Network);

    public static Error From(Exception exception) => exception switch
    {
        SshAuthenticationException => AuthFailed,
        SshConnectionException { Message: var message } when message.Contains("algorithm", StringComparison.OrdinalIgnoreCase) => AlgorithmUnsupported,
        SshConnectionException or SshException or SocketException or ProxyException or TimeoutException or SshOperationTimeoutException => ConnectFailed,
        _ => ConnectFailed,
    };
}
