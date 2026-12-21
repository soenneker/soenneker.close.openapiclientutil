using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Soenneker.Close.HttpClients.Abstract;

namespace Soenneker.Close.OpenApiClientUtil.Tests;

internal sealed class DeferredHttpClient : ICloseOpenApiHttpClient
{
    private readonly HttpClient _http = new() { BaseAddress = new Uri("https://example.invalid/") };
    private readonly TaskCompletionSource<HttpClient> _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _calls;

    public int Calls => Volatile.Read(ref _calls);

    public ValueTask<HttpClient> Get(CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _calls);
        return new ValueTask<HttpClient>(_ready.Task.WaitAsync(cancellationToken));
    }

    public void Complete() => _ready.SetResult(_http);

    public void Dispose() => _http.Dispose();

    public ValueTask DisposeAsync()
    {
        Dispose();
        return default;
    }
}
