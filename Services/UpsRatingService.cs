using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Globalization;
using System.Linq;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using OpenTelemetry.Trace;
using ups_shipping_calc.Models;
using ups_shipping_calc.Options;

namespace ups_shipping_calc.Services;

public class UpsRatingService : IUpsRatingService
{
    public const string ActivitySourceName = "ups-shipping-calc.rating-service";
    public const string MeterName = "ups-shipping-calc.rating-service";

    private static readonly ActivitySource ActivitySource = new(ActivitySourceName);
    private static readonly Meter Meter = new(MeterName);
    private static readonly Counter<long> RateRequestCounter = Meter.CreateCounter<long>(
        "ups.rating.requests",
        unit: "requests",
        description: "Total number of UPS rating requests submitted.");
    private static readonly Counter<long> RateRequestFailures = Meter.CreateCounter<long>(
        "ups.rating.failures",
        unit: "requests",
        description: "Number of UPS rating requests that resulted in an error.");
    private static readonly Histogram<double> RateRequestDuration = Meter.CreateHistogram<double>(
        "ups.rating.duration",
        unit: "ms",
        description: "UPS rating request duration.");

    private const string TokenCacheKey = "ups.oauth-token";
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = null,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly UpsOptions _options;
    private readonly IMemoryCache _cache;
    private readonly ILogger<UpsRatingService> _logger;

    public UpsRatingService(
        IHttpClientFactory httpClientFactory,
        IOptions<UpsOptions> options,
        IMemoryCache cache,
        ILogger<UpsRatingService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _options = options.Value;
        _cache = cache;
        _logger = logger;
    }

    public async Task<IReadOnlyList<UpsRateQuote>> GetRatesAsync(UpsRateRequest request, CancellationToken cancellationToken = default)
    {
        using var activity = ActivitySource.StartActivity("UPS Rating Request", ActivityKind.Client);
        activity?.SetTag("ups.service_code", request.ServiceCode);
        activity?.SetTag("ups.packaging_type", request.PackagingType);
        activity?.SetTag("ups.ship_to.country", request.ShipTo.CountryCode);
        activity?.SetTag("ups.ship_to.residential", request.ShipToResidential);
        activity?.SetTag("ups.package.weight", request.PackageWeight);

        RateRequestCounter.Add(1);
        var stopwatch = Stopwatch.StartNew();

        try
        {
            ValidateConfiguration();

            var token = await GetAccessTokenAsync(cancellationToken).ConfigureAwait(false);
            var client = _httpClientFactory.CreateClient("UpsApi");
            var endpoint = $"{_options.BaseUrl.TrimEnd('/')}/api/rating/v2205/Rate";

            var payload = BuildRateRequestBody(request);
            using var httpRequest = new HttpRequestMessage(HttpMethod.Post, endpoint)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };

            httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            httpRequest.Headers.Accept.Clear();
            httpRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            using var response = await client.SendAsync(httpRequest, cancellationToken).ConfigureAwait(false);
            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                var error = TryReadErrorMessage(responseBody);
                _logger.LogWarning("UPS rating API returned {StatusCode}: {Error}", response.StatusCode, error ?? responseBody);
                throw new UpsApiException(error ?? $"UPS rating API failed with status code {(int)response.StatusCode}.");
            }

            var quotes = ParseQuotes(responseBody);
            activity?.SetTag("ups.response.quote_count", quotes.Count);
            if (quotes.Count > 0)
            {
                activity?.SetTag("ups.response.currency", quotes[0].CurrencyCode);
            }

            stopwatch.Stop();
            RateRequestDuration.Record(stopwatch.Elapsed.TotalMilliseconds);
            activity?.SetStatus(ActivityStatusCode.Ok);
            return quotes;
        }
        catch (UpsApiException ex)
        {
            stopwatch.Stop();
            RateRequestFailures.Add(1);
            RateRequestDuration.Record(stopwatch.Elapsed.TotalMilliseconds);
            TagException(activity, ex);
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            throw;
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            RateRequestFailures.Add(1);
            RateRequestDuration.Record(stopwatch.Elapsed.TotalMilliseconds);
            TagException(activity, ex);
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            throw;
        }
    }

    private void ValidateConfiguration()
    {
        if (string.IsNullOrWhiteSpace(_options.ClientId) || string.IsNullOrWhiteSpace(_options.ClientSecret))
        {
            throw new UpsApiException("UPS API credentials are not configured. Update appsettings or user secrets.");
        }
    }

    private async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken)
    {
        if (_cache.TryGetValue<string>(TokenCacheKey, out var cachedToken) && !string.IsNullOrWhiteSpace(cachedToken))
        {
            return cachedToken;
        }

        var client = _httpClientFactory.CreateClient("UpsOAuth");
        var tokenEndpoint = $"{_options.OAuthUrl.TrimEnd('/')}/security/v1/oauth/token";

        using var request = new HttpRequestMessage(HttpMethod.Post, tokenEndpoint);
        request.Headers.Accept.Clear();
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_options.ClientId}:{_options.ClientSecret}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);

        request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials"
        });

        using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            var error = TryReadErrorMessage(body) ?? "Unable to acquire UPS OAuth token.";
            throw new UpsApiException(error);
        }

        var token = ParseToken(body, out var expiresInSeconds);
        var cacheLifetime = TimeSpan.FromSeconds(Math.Max(expiresInSeconds - 60, 120));
        _cache.Set(TokenCacheKey, token, cacheLifetime);
        return token;
    }

    private static string ParseToken(string json, out int expiresIn)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        if (!root.TryGetProperty("access_token", out var tokenElement))
        {
            throw new UpsApiException("Token response did not include access_token.");
        }

        var token = tokenElement.GetString();
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new UpsApiException("Token response included an empty access_token value.");
        }

        expiresIn = 3600;
        if (root.TryGetProperty("expires_in", out var expiresElement) && expiresElement.TryGetInt32(out var parsed))
        {
            expiresIn = parsed;
        }

        return token;
    }

    private static void TagException(Activity? activity, Exception ex)
    {
        if (activity is null)
        {
            return;
        }

        activity.SetTag("exception.type", ex.GetType().FullName);
        activity.SetTag("exception.message", ex.Message);
        if (!string.IsNullOrWhiteSpace(ex.StackTrace))
        {
            activity.SetTag("exception.stacktrace", ex.StackTrace);
        }
    }

    private string BuildRateRequestBody(UpsRateRequest request)
    {
        var body = new
        {
            RateRequest = new
            {
                Request = new
                {
                    TransactionReference = new
                    {
                        CustomerContext = string.IsNullOrWhiteSpace(_options.CustomerContext)
                            ? request.Shipper.Name
                            : _options.CustomerContext
                    }
                },
                Shipment = new
                {
                    Shipper = SerializeAddress(request.Shipper, includeResidential: false, includeAccount: true, accountNumber: _options.AccountNumber),
                    ShipTo = SerializeAddress(request.ShipTo, includeResidential: request.ShipToResidential),
                    ShipFrom = request.ShipFrom is null ? null : SerializeAddress(request.ShipFrom, includeResidential: false),
                    Service = new
                    {
                        Code = request.ServiceCode
                    },
                    Package = new object[]
                    {
                        new
                        {
                            PackagingType = new
                            {
                                Code = request.PackagingType
                            },
                            PackageWeight = new
                            {
                                UnitOfMeasurement = new
                                {
                                    Code = request.WeightUnit
                                },
                                Weight = request.PackageWeight.ToString("0.###", CultureInfo.InvariantCulture)
                            },
                            Dimensions = request.Length.HasValue && request.Width.HasValue && request.Height.HasValue
                                ? new
                                {
                                    UnitOfMeasurement = new { Code = request.DimensionUnit },
                                    Length = request.Length.Value.ToString("0.##", CultureInfo.InvariantCulture),
                                    Width = request.Width.Value.ToString("0.##", CultureInfo.InvariantCulture),
                                    Height = request.Height.Value.ToString("0.##", CultureInfo.InvariantCulture)
                                }
                                : null
                        }
                    }
                }
            }
        };

        return JsonSerializer.Serialize(body, SerializerOptions);
    }

    private static object SerializeAddress(UpsAddress address, bool includeResidential, bool includeAccount = false, string? accountNumber = null)
    {
        return new
        {
            Name = address.Name,
            ShipperNumber = includeAccount && !string.IsNullOrWhiteSpace(accountNumber) ? accountNumber : null,
            Address = new
            {
                AddressLine = new[]
                {
                    address.AddressLine1,
                    string.IsNullOrWhiteSpace(address.AddressLine2) ? null : address.AddressLine2
                }.Where(line => !string.IsNullOrWhiteSpace(line)).ToArray(),
                City = address.City,
                StateProvinceCode = address.StateProvinceCode,
                PostalCode = address.PostalCode,
                CountryCode = address.CountryCode,
                ResidentialAddressIndicator = includeResidential ? string.Empty : null
            }
        };
    }

    private IReadOnlyList<UpsRateQuote> ParseQuotes(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (!root.TryGetProperty("RateResponse", out var rateResponse))
        {
            throw new UpsApiException("UPS response did not include RateResponse.");
        }

        if (rateResponse.TryGetProperty("Response", out var responseMeta))
        {
            var status = ExtractStatusMessage(responseMeta);
            if (!rateResponse.TryGetProperty("RatedShipment", out var _))
            {
                throw new UpsApiException(status ?? "UPS returned no rate data.");
            }
        }

        if (!rateResponse.TryGetProperty("RatedShipment", out var shipmentsElement))
        {
            throw new UpsApiException("UPS response did not include any RatedShipment entries.");
        }

        var quotes = new List<UpsRateQuote>();
        switch (shipmentsElement.ValueKind)
        {
            case JsonValueKind.Object:
                quotes.Add(ParseQuote(shipmentsElement));
                break;
            case JsonValueKind.Array:
                foreach (var element in shipmentsElement.EnumerateArray())
                {
                    quotes.Add(ParseQuote(element));
                }
                break;
            default:
                throw new UpsApiException("RatedShipment payload was in an unexpected format.");
        }

        if (quotes.Count == 0)
        {
            throw new UpsApiException("UPS returned an empty rate list.");
        }

        return quotes;
    }

    private UpsRateQuote ParseQuote(JsonElement element)
    {
        var serviceCode = GetString(element, "Service", "Code");
        var serviceDescription = GetString(element, "Service", "Description");

    var currencyCode = GetString(element, "TotalCharges", "CurrencyCode");
    var monetaryValue = GetString(element, "TotalCharges", "MonetaryValue");
    var total = decimal.TryParse(monetaryValue, NumberStyles.Any, CultureInfo.InvariantCulture, out var value)
            ? value
            : 0m;

        var guaranteed = GetString(element, "GuaranteedDelivery", "BusinessDaysInTransit");
        var alerts = ExtractAlerts(element);

        return new UpsRateQuote
        {
            ServiceCode = serviceCode,
            ServiceDescription = serviceDescription,
            TotalCharge = total,
            CurrencyCode = currencyCode,
            GuaranteedDelivery = string.IsNullOrWhiteSpace(guaranteed) ? null : $"{guaranteed} business days",
            Warnings = alerts
        };
    }

    private static IReadOnlyList<string> ExtractAlerts(JsonElement element)
    {
        if (!element.TryGetProperty("RatedShipmentAlert", out var alertElement))
        {
            return Array.Empty<string>();
        }

        var items = new List<string>();
        if (alertElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var alert in alertElement.EnumerateArray())
            {
                var message = GetString(alert, "Description");
                if (!string.IsNullOrWhiteSpace(message))
                {
                    items.Add(message);
                }
            }
        }
        else if (alertElement.ValueKind == JsonValueKind.Object)
        {
            var message = GetString(alertElement, "Description");
            if (!string.IsNullOrWhiteSpace(message))
            {
                items.Add(message);
            }
        }

        return items;
    }

    private static string? ExtractStatusMessage(JsonElement responseMeta)
    {
        if (responseMeta.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var messages = new List<string>();
        if (responseMeta.TryGetProperty("ResponseStatus", out var statusElement))
        {
            var desc = GetString(statusElement, "Description");
            if (!string.IsNullOrWhiteSpace(desc))
            {
                messages.Add(desc);
            }
        }

        if (responseMeta.TryGetProperty("Alert", out var alerts))
        {
            if (alerts.ValueKind == JsonValueKind.Array)
            {
                foreach (var alert in alerts.EnumerateArray())
                {
                    var message = GetString(alert, "Description");
                    if (!string.IsNullOrWhiteSpace(message))
                    {
                        messages.Add(message);
                    }
                }
            }
            else if (alerts.ValueKind == JsonValueKind.Object)
            {
                var message = GetString(alerts, "Description");
                if (!string.IsNullOrWhiteSpace(message))
                {
                    messages.Add(message);
                }
            }
        }

        if (messages.Count == 0 && responseMeta.TryGetProperty("Error", out var errorElement))
        {
            var message = GetString(errorElement, "ErrorDescription");
            if (!string.IsNullOrWhiteSpace(message))
            {
                messages.Add(message);
            }
        }

        return messages.Count == 0 ? null : string.Join("; ", messages);
    }

    private static string? TryReadErrorMessage(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.TryGetProperty("response", out var responseElement) && responseElement.TryGetProperty("errors", out var errors))
            {
                if (errors.ValueKind == JsonValueKind.Array)
                {
                    foreach (var error in errors.EnumerateArray())
                    {
                        var message = GetString(error, "message");
                        if (!string.IsNullOrWhiteSpace(message))
                        {
                            return message;
                        }
                    }
                }
                else if (errors.ValueKind == JsonValueKind.Object)
                {
                    var message = GetString(errors, "message");
                    if (!string.IsNullOrWhiteSpace(message))
                    {
                        return message;
                    }
                }
            }

            if (root.TryGetProperty("error_description", out var errorDescription))
            {
                var message = errorDescription.GetString();
                if (!string.IsNullOrWhiteSpace(message))
                {
                    return message;
                }
            }

            if (root.TryGetProperty("message", out var messageElement))
            {
                var message = messageElement.GetString();
                if (!string.IsNullOrWhiteSpace(message))
                {
                    return message;
                }
            }
        }
        catch (JsonException)
        {
            return null;
        }

        return null;
    }

    private static string GetString(JsonElement element, string propertyName)
    {
        if (element.TryGetProperty(propertyName, out var property) && property.ValueKind == JsonValueKind.String)
        {
            return property.GetString() ?? string.Empty;
        }

        return string.Empty;
    }

    private static string GetString(JsonElement element, string propertyName, string childPropertyName)
    {
        if (!element.TryGetProperty(propertyName, out var nested) || nested.ValueKind != JsonValueKind.Object)
        {
            return string.Empty;
        }

        return GetString(nested, childPropertyName);
    }
}
