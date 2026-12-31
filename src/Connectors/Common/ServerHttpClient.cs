using System.Net.Http.Headers;
using System.Text;
using MyDataAdministrator.Application.Abstractions.Connectors;

namespace MyDataAdministrator.Connectors.Common;

/// <summary>The HTTP client of a database server that speaks JSON over HTTP: its route, its TLS material and the user of the profile.</summary>
public static class ServerHttpClient
{
    /// <summary>Whether the profile has a user and a password to send.</summary>
    public static bool HasCredentials(ConnectionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return !string.IsNullOrWhiteSpace(options.UserName) && options.Secret is not null;
    }

    /// <summary>Creates the client; the user and the password, when there are, go as Basic authentication.</summary>
    /// <param name="options">Connection options.</param>
    /// <param name="tls">Certificates of the profile.</param>
    /// <param name="address">Base address, without credentials.</param>
    /// <param name="timeout">Longest request.</param>
    public static HttpClient Create(ConnectionOptions options, TlsMaterial tls, Uri address, TimeSpan timeout)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(tls);

        // A redirect would send a write a second time, or somewhere else.
        var handler = new SocketsHttpHandler { AllowAutoRedirect = false };
        if (SocksRoute.Proxy(options) is { } proxy)
        {
            handler.Proxy = proxy;
        }

        handler.SslOptions.RemoteCertificateValidationCallback = tls.ValidationCallback;
        if (tls.ClientCertificate is { } certificate)
        {
            handler.SslOptions.ClientCertificates = [certificate];
        }

        var client = new HttpClient(handler) { BaseAddress = address, Timeout = timeout };
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (HasCredentials(options))
        {
            var token = Convert.ToBase64String(Encoding.UTF8.GetBytes(options.UserName!.Trim() + ":" + new string(options.Secret!.Value.Span)));
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", token);
        }

        return client;
    }
}
