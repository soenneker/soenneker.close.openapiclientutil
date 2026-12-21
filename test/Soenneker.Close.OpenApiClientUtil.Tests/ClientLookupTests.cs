using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;

namespace Soenneker.Close.OpenApiClientUtil.Tests;

public sealed class ClientLookupTests
{
    [Test]
    public async Task DelayedInitializationAndCachedLookupsReturnTheSameClient(CancellationToken cancellationToken)
    {
        using var provider = new DeferredHttpClient();
        IConfiguration config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        config["Close:ApiKey"] = "test";
        await using var wrapper = new CloseOpenApiClientUtil(provider, config);
        var first = wrapper.Get(cancellationToken);
        var second = wrapper.Get(cancellationToken);
        provider.Complete();

        var client = await first;
        var concurrent = await second;
        var cached = wrapper.Get(cancellationToken);
        if (!cached.IsCompletedSuccessfully || !ReferenceEquals(client, await cached) ||
            !ReferenceEquals(client, concurrent) || provider.Calls != 1)
            throw new InvalidOperationException("Expected a single shared client.");
    }

    [Test]
    public async Task CanceledLookupCanBeRetriedAndDisposalFaultsTheReturnedTask(CancellationToken cancellationToken)
    {
        using var provider = new DeferredHttpClient();
        IConfiguration config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        config["Close:ApiKey"] = "test";
        var wrapper = new CloseOpenApiClientUtil(provider, config);
        await using (wrapper)
        {
            try
            {
                await wrapper.Get(new CancellationToken(true));
                throw new InvalidOperationException("Expected cancellation.");
            }
            catch (OperationCanceledException)
            {
            }

            provider.Complete();
            _ = await wrapper.Get(cancellationToken);
        }

        var disposed = wrapper.Get(cancellationToken);
        try
        {
            await disposed;
            throw new InvalidOperationException("Expected disposal to fail the lookup.");
        }
        catch (ObjectDisposedException)
        {
        }
    }
}
