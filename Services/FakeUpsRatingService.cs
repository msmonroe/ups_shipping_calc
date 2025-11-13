using ups_shipping_calc.Models;

namespace ups_shipping_calc.Services;

public sealed class FakeUpsRatingService : IUpsRatingService
{
    private static readonly IReadOnlyList<UpsRateQuote> SampleQuotes =
    [
        new UpsRateQuote
        {
            ServiceCode = "03",
            ServiceDescription = "UPS Ground",
            TotalCharge = 12.75m,
            CurrencyCode = "USD",
            GuaranteedDelivery = "2 business days"
        },
        new UpsRateQuote
        {
            ServiceCode = "02",
            ServiceDescription = "UPS 2nd Day Air",
            TotalCharge = 24.10m,
            CurrencyCode = "USD",
            GuaranteedDelivery = "2 business days"
        },
        new UpsRateQuote
        {
            ServiceCode = "01",
            ServiceDescription = "UPS Next Day Air",
            TotalCharge = 41.35m,
            CurrencyCode = "USD",
            GuaranteedDelivery = "Next business day"
        }
    ];

    public Task<IReadOnlyList<UpsRateQuote>> GetRatesAsync(UpsRateRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(SampleQuotes);
    }
}
