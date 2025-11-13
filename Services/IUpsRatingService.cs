using ups_shipping_calc.Models;

namespace ups_shipping_calc.Services;

public interface IUpsRatingService
{
    Task<IReadOnlyList<UpsRateQuote>> GetRatesAsync(UpsRateRequest request, CancellationToken cancellationToken = default);
}
