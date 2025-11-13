using System.ComponentModel.DataAnnotations;

namespace ups_shipping_calc.Models;

public class RateRequestViewModel
{
    [Required]
    [Display(Name = "Shipper Name")]
    public string ShipperName { get; set; } = string.Empty;

    [Required]
    [Display(Name = "Shipper Address Line 1")]
    public string ShipperAddressLine1 { get; set; } = string.Empty;

    [Display(Name = "Shipper Address Line 2")]
    public string? ShipperAddressLine2 { get; set; }

    [Required]
    [Display(Name = "Shipper City")]
    public string ShipperCity { get; set; } = string.Empty;

    [Required]
    [Display(Name = "Shipper State/Province")]
    public string ShipperStateProvince { get; set; } = string.Empty;

    [Required]
    [Display(Name = "Shipper Postal Code")]
    public string ShipperPostalCode { get; set; } = string.Empty;

    [Required]
    [Display(Name = "Shipper Country Code")]
    [StringLength(2, MinimumLength = 2)]
    public string ShipperCountryCode { get; set; } = "US";

    [Required]
    [Display(Name = "Ship To Name")]
    public string ShipToName { get; set; } = string.Empty;

    [Required]
    [Display(Name = "Ship To Address Line 1")]
    public string ShipToAddressLine1 { get; set; } = string.Empty;

    [Display(Name = "Ship To Address Line 2")]
    public string? ShipToAddressLine2 { get; set; }

    [Required]
    [Display(Name = "Ship To City")]
    public string ShipToCity { get; set; } = string.Empty;

    [Required]
    [Display(Name = "Ship To State/Province")]
    public string ShipToStateProvince { get; set; } = string.Empty;

    [Required]
    [Display(Name = "Ship To Postal Code")]
    public string ShipToPostalCode { get; set; } = string.Empty;

    [Required]
    [Display(Name = "Ship To Country Code")]
    [StringLength(2, MinimumLength = 2)]
    public string ShipToCountryCode { get; set; } = "US";

    [Display(Name = "Residential Delivery")]
    public bool ShipToResidential { get; set; }

    [Required]
    [Range(0.1, 150)]
    [Display(Name = "Package Weight")]
    public decimal PackageWeight { get; set; } = 1;

    [Display(Name = "Weight Unit")]
    public string WeightUnit { get; set; } = "LBS";

    [Display(Name = "Package Length")]
    [Range(0.0, 165, ErrorMessage = "Length must be positive")] // dims optional but ensure non-negative
    public decimal? Length { get; set; }

    [Display(Name = "Package Width")]
    [Range(0.0, 165, ErrorMessage = "Width must be positive")]
    public decimal? Width { get; set; }

    [Display(Name = "Package Height")]
    [Range(0.0, 165, ErrorMessage = "Height must be positive")]
    public decimal? Height { get; set; }

    [Display(Name = "Dimension Unit")]
    public string DimensionUnit { get; set; } = "IN";

    [Required]
    [Display(Name = "Service")]
    public string ServiceCode { get; set; } = "03";

    [Display(Name = "Packaging Type")]
    public string PackagingType { get; set; } = "02";

    public IReadOnlyList<UpsRateQuote>? Quotes { get; set; }
    public string? ErrorMessage { get; set; }
}
