using System.Net;
using System.Net.Http;
using System.Text;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ups_shipping_calc.Models;
using ups_shipping_calc.Options;
using ups_shipping_calc.Services;
using Xunit;

namespace ups_shipping_calc.Tests;

public class UpsRatingServiceTests
{
    [Fact]
    public async Task GetRatesAsync_ReturnsQuotes_WhenApiSucceeds()
    {
        var handlers = new Dictionary<string, HttpMessageHandler>
        {
            ["UpsOAuth"] = new StubHttpMessageHandler((request, _) =>
            {
                Assert.Equal(HttpMethod.Post, request.Method);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"access_token\":\"token-123\",\"expires_in\":3600}", Encoding.UTF8, "application/json")
                });
            }),
            ["UpsApi"] = new StubHttpMessageHandler((request, _) =>
            {
                Assert.Equal(HttpMethod.Post, request.Method);
                var json = "{\"RateResponse\":{\"Response\":{\"ResponseStatus\":{\"Description\":\"Success\"}},\"RatedShipment\":[{\"Service\":{\"Code\":\"03\",\"Description\":\"UPS Ground\"},\"TotalCharges\":{\"CurrencyCode\":\"USD\",\"MonetaryValue\":\"10.50\"},\"GuaranteedDelivery\":{\"BusinessDaysInTransit\":\"2\"}}]}}";
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                });
            })
        };

        var service = CreateService(handlers);

        var request = new UpsRateRequest
        {
            Shipper = new UpsAddress
            {
                Name = "Sender",
                AddressLine1 = "123 Main",
                City = "Austin",
                StateProvinceCode = "TX",
                PostalCode = "73301",
                CountryCode = "US"
            },
            ShipTo = new UpsAddress
            {
                Name = "Receiver",
                AddressLine1 = "456 Market",
                City = "Seattle",
                StateProvinceCode = "WA",
                PostalCode = "98101",
                CountryCode = "US"
            },
            ServiceCode = "03",
            PackagingType = "02",
            PackageWeight = 5.5m
        };

        var quotes = await service.GetRatesAsync(request);

        var quote = Assert.Single(quotes);
        Assert.Equal("03", quote.ServiceCode);
        Assert.Equal("UPS Ground", quote.ServiceDescription);
        Assert.Equal(10.50m, quote.TotalCharge);
        Assert.Equal("USD", quote.CurrencyCode);
        Assert.Equal("2 business days", quote.GuaranteedDelivery);
    }

    [Fact]
    public async Task GetRatesAsync_ThrowsUpsApiException_WhenUpsReturnsError()
    {
        var handlers = new Dictionary<string, HttpMessageHandler>
        {
            ["UpsOAuth"] = new StubHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"access_token\":\"token-123\",\"expires_in\":3600}", Encoding.UTF8, "application/json")
            })),
            ["UpsApi"] = new StubHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest)
            {
                Content = new StringContent("{\"response\":{\"errors\":[{\"message\":\"invalid request\"}]}}", Encoding.UTF8, "application/json")
            }))
        };

        var service = CreateService(handlers);

        var request = new UpsRateRequest
        {
            Shipper = new UpsAddress
            {
                Name = "Sender",
                AddressLine1 = "123 Main",
                City = "Austin",
                StateProvinceCode = "TX",
                PostalCode = "73301",
                CountryCode = "US"
            },
            ShipTo = new UpsAddress
            {
                Name = "Receiver",
                AddressLine1 = "456 Market",
                City = "Seattle",
                StateProvinceCode = "WA",
                PostalCode = "98101",
                CountryCode = "US"
            },
            ServiceCode = "03",
            PackagingType = "02",
            PackageWeight = 5.5m
        };

        var ex = await Assert.ThrowsAsync<UpsApiException>(() => service.GetRatesAsync(request));
        Assert.Contains("invalid request", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetRatesAsync_ThrowsUpsApiException_WhenCredentialsMissing()
    {
        var handlers = new Dictionary<string, HttpMessageHandler>
        {
            ["UpsOAuth"] = new StubHttpMessageHandler((_, _) => throw new InvalidOperationException("OAuth should not be called")),
            ["UpsApi"] = new StubHttpMessageHandler((_, _) => throw new InvalidOperationException("Rating API should not be called"))
        };

    var options = Microsoft.Extensions.Options.Options.Create(new UpsOptions());
        var service = new UpsRatingService(
            new StubHttpClientFactory(handlers),
            options,
            new MemoryCache(new MemoryCacheOptions()),
            NullLogger<UpsRatingService>.Instance);

        var request = new UpsRateRequest
        {
            Shipper = new UpsAddress
            {
                Name = "Sender",
                AddressLine1 = "123 Main",
                City = "Austin",
                StateProvinceCode = "TX",
                PostalCode = "73301",
                CountryCode = "US"
            },
            ShipTo = new UpsAddress
            {
                Name = "Receiver",
                AddressLine1 = "456 Market",
                City = "Seattle",
                StateProvinceCode = "WA",
                PostalCode = "98101",
                CountryCode = "US"
            },
            ServiceCode = "03",
            PackagingType = "02",
            PackageWeight = 5.5m
        };

        await Assert.ThrowsAsync<UpsApiException>(() => service.GetRatesAsync(request));
    }

    private static UpsRatingService CreateService(IDictionary<string, HttpMessageHandler> handlers)
    {
    var options = Microsoft.Extensions.Options.Options.Create(new UpsOptions
        {
            ClientId = "client-id",
            ClientSecret = "client-secret",
            BaseUrl = "https://example.com",
            OAuthUrl = "https://example.com",
            AccountNumber = "A1234"
        });

        return new UpsRatingService(
            new StubHttpClientFactory(handlers),
            options,
            new MemoryCache(new MemoryCacheOptions()),
            NullLogger<UpsRatingService>.Instance);
    }

    private sealed class StubHttpClientFactory : IHttpClientFactory
    {
        private readonly IDictionary<string, HttpMessageHandler> _handlers;

        public StubHttpClientFactory(IDictionary<string, HttpMessageHandler> handlers)
        {
            _handlers = handlers;
        }

        public HttpClient CreateClient(string name)
        {
            if (!_handlers.TryGetValue(name, out var handler))
            {
                throw new InvalidOperationException($"No handler registered for client '{name}'.");
            }

            return new HttpClient(handler, disposeHandler: false);
        }
    }

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _handler;

        public StubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
        {
            _handler = handler;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => _handler(request, cancellationToken);
    }
}
