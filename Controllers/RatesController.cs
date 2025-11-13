using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Options;
using ups_shipping_calc.Models;
using ups_shipping_calc.Options;
using ups_shipping_calc.Services;

namespace ups_shipping_calc.Controllers;

public class RatesController : Controller
{
    private readonly IUpsRatingService _ratingService;
    private readonly UpsOptions _options;
    private readonly ILogger<RatesController> _logger;

    public RatesController(IUpsRatingService ratingService, IOptions<UpsOptions> options, ILogger<RatesController> logger)
    {
        _ratingService = ratingService;
        _options = options.Value;
        _logger = logger;
    }

    [HttpGet]
    public IActionResult Index()
    {
        PopulateLookups();

        var model = new RateRequestViewModel
        {
            ServiceCode = "03",
            WeightUnit = "LBS",
            DimensionUnit = "IN",
            PackagingType = "02"
        };

        if (!string.IsNullOrWhiteSpace(_options.AccountNumber))
        {
            ViewData["AccountNumber"] = _options.AccountNumber;
        }

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Index(RateRequestViewModel model, CancellationToken cancellationToken)
    {
        PopulateLookups();

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        try
        {
            var request = MapToRequest(model);
            var quotes = await _ratingService.GetRatesAsync(request, cancellationToken).ConfigureAwait(false);
            model.Quotes = quotes;
        }
        catch (UpsApiException ex)
        {
            _logger.LogWarning(ex, "UPS API returned an error");
            ModelState.AddModelError(string.Empty, ex.Message);
            model.ErrorMessage = ex.Message;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error while requesting UPS rates");
            const string friendlyMessage = "An unexpected error occurred while retrieving rates. Please try again.";
            ModelState.AddModelError(string.Empty, friendlyMessage);
            model.ErrorMessage = friendlyMessage;
        }

        if (!string.IsNullOrWhiteSpace(_options.AccountNumber))
        {
            ViewData["AccountNumber"] = _options.AccountNumber;
        }

        return View(model);
    }

    private UpsRateRequest MapToRequest(RateRequestViewModel model)
    {
        var shipper = new UpsAddress
        {
            Name = model.ShipperName,
            AddressLine1 = model.ShipperAddressLine1,
            AddressLine2 = model.ShipperAddressLine2,
            City = model.ShipperCity,
            StateProvinceCode = model.ShipperStateProvince,
            PostalCode = model.ShipperPostalCode,
            CountryCode = model.ShipperCountryCode
        };

        var shipmentRequest = new UpsRateRequest
        {
            Shipper = shipper,
            ShipFrom = new UpsAddress
            {
                Name = model.ShipperName,
                AddressLine1 = model.ShipperAddressLine1,
                AddressLine2 = model.ShipperAddressLine2,
                City = model.ShipperCity,
                StateProvinceCode = model.ShipperStateProvince,
                PostalCode = model.ShipperPostalCode,
                CountryCode = model.ShipperCountryCode
            },
            ShipTo = new UpsAddress
            {
                Name = model.ShipToName,
                AddressLine1 = model.ShipToAddressLine1,
                AddressLine2 = model.ShipToAddressLine2,
                City = model.ShipToCity,
                StateProvinceCode = model.ShipToStateProvince,
                PostalCode = model.ShipToPostalCode,
                CountryCode = model.ShipToCountryCode
            },
            ServiceCode = model.ServiceCode,
            PackagingType = model.PackagingType,
            PackageWeight = model.PackageWeight,
            WeightUnit = model.WeightUnit,
            ShipToResidential = model.ShipToResidential,
            Length = model.Length,
            Width = model.Width,
            Height = model.Height,
            DimensionUnit = model.DimensionUnit
        };

        return shipmentRequest;
    }

    private void PopulateLookups()
    {
        ViewBag.ServiceOptions = new List<SelectListItem>
        {
            new("UPS Next Day Air", "01"),
            new("UPS 2nd Day Air", "02"),
            new("UPS Ground", "03"),
            new("UPS Worldwide Express", "07"),
            new("UPS Worldwide Expedited", "08"),
            new("UPS Standard", "11"),
            new("UPS Worldwide Saver", "65")
        };

        ViewBag.PackagingOptions = new List<SelectListItem>
        {
            new("Customer Supplied Package", "02"),
            new("UPS Letter", "01"),
            new("UPS Tube", "03"),
            new("UPS Pak", "04")
        };

        ViewBag.WeightUnits = new List<SelectListItem>
        {
            new("Pounds (LBS)", "LBS"),
            new("Kilograms (KGS)", "KGS")
        };

        ViewBag.DimensionUnits = new List<SelectListItem>
        {
            new("Inches (IN)", "IN"),
            new("Centimeters (CM)", "CM")
        };
    }
}
