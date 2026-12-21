using System;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Kiota.Http.HttpClientLibrary;
using Soenneker.Extensions.Configuration;
using Soenneker.Extensions.ValueTask;
using Soenneker.Close.HttpClients.Abstract;
using Soenneker.Close.OpenApiClientUtil.Abstract;
using Soenneker.Close.OpenApiClient;
using Soenneker.Kiota.GenericAuthenticationProvider;
using Soenneker.Utils.AsyncSingleton;

namespace Soenneker.Close.OpenApiClientUtil;

/// <inheritdoc cref="ICloseOpenApiClientUtil" />
public sealed class CloseOpenApiClientUtil : ICloseOpenApiClientUtil
{
    private readonly AsyncSingleton<ClientState> _client;

    public CloseOpenApiClientUtil(ICloseOpenApiHttpClient httpClientUtil, IConfiguration configuration)
    {
        _client = new AsyncSingleton<ClientState>((httpClientUtil, configuration), static async (state, token) =>
        {
            var (clientProvider, config) = ((ICloseOpenApiHttpClient, IConfiguration))state;
            HttpClient httpClient = await clientProvider.Get(token).NoSync();

            var apiKey = config.GetStringStrict("Close:ApiKey");
            string authHeaderName = config["Close:AuthHeaderName"] ?? "Authorization";
            string? authHeaderValueTemplate = config["Close:AuthHeaderValueTemplate"];
            string authHeaderValue = authHeaderValueTemplate is null
                ? CreateBasicHeader(apiKey)
                : authHeaderValueTemplate.Replace("{token}", apiKey, StringComparison.Ordinal);

            var requestAdapter = new HttpClientRequestAdapter(
                new GenericAuthenticationProvider(headerName: authHeaderName, headerValue: authHeaderValue),
                httpClient: httpClient);

            return new ClientState(new CloseOpenApiClient(requestAdapter), requestAdapter);
        });
    }

    public ValueTask<CloseOpenApiClient> Get(CancellationToken cancellationToken = default)
    {
        ValueTask<ClientState> pending;
        try
        {
            pending = _client.Get(cancellationToken);
        }
        catch (ObjectDisposedException ex)
        {
            return ValueTask.FromException<CloseOpenApiClient>(ex);
        }

        return pending.IsCompletedSuccessfully
            ? new ValueTask<CloseOpenApiClient>(pending.Result.Client)
            : AwaitClient(pending);

        static async ValueTask<CloseOpenApiClient> AwaitClient(ValueTask<ClientState> task) =>
            (await task.NoSync()).Client;
    }

    private static string CreateBasicHeader(string apiKey)
    {
        const string prefix = "Basic ";
        int byteCount = checked(Encoding.UTF8.GetByteCount(apiKey) + 1);
        int length = checked(prefix.Length + (byteCount + 2) / 3 * 4);
        return string.Create(length, (apiKey, byteCount), static (destination, state) =>
        {
            prefix.AsSpan().CopyTo(destination);
            Span<byte> bytes = state.byteCount <= 256 ? stackalloc byte[state.byteCount] : new byte[state.byteCount];
            try
            {
                Encoding.UTF8.GetBytes(state.apiKey, bytes);
                bytes[^1] = (byte)':';
                Convert.TryToBase64Chars(bytes, destination[prefix.Length..], out _);
            }
            finally
            {
                System.Security.Cryptography.CryptographicOperations.ZeroMemory(bytes);
            }
        });
    }

    public void Dispose()
    {
        _client.Dispose();
    }

    public ValueTask DisposeAsync()
    {
        return _client.DisposeAsync();
    }

    private sealed class ClientState : IDisposable
    {
        private readonly HttpClientRequestAdapter _requestAdapter;

        public CloseOpenApiClient Client { get; }

        public ClientState(CloseOpenApiClient client, HttpClientRequestAdapter requestAdapter)
        {
            Client = client;
            _requestAdapter = requestAdapter;
        }

        public void Dispose()
        {
            _requestAdapter.Dispose();
        }
    }
}
