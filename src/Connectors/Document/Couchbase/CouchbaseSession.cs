using MyDataAdministrator.Connectors.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.Couchbase;

/// <summary>Two HTTP clients with the credentials of the profile: the cluster manager (buckets and scopes) and the query service.</summary>
internal sealed class CouchbaseSession(HttpClient management, HttpClient query, string? bucket, bool readOnly, SessionDescriptor descriptor)
    : ReadOnlyDatabaseSession(descriptor, readOnly, CouchbaseErrors.Unsupported)
{
    public HttpClient Management => management;

    public HttpClient Query => query;

    /// <summary>Bucket of the profile; null when the profile names none.</summary>
    public string? Bucket => bucket;

    protected override ValueTask CloseAsync()
    {
        management.Dispose();
        query.Dispose();
        return ValueTask.CompletedTask;
    }
}
