using System.ComponentModel.DataAnnotations;

namespace ups_shipping_calc.Models;

public class UpsAddress
{
    [Required]
    public string Name { get; set; } = string.Empty;

    [Required]
    public string AddressLine1 { get; set; } = string.Empty;

    public string? AddressLine2 { get; set; }

    [Required]
    public string City { get; set; } = string.Empty;

    [Required]
    public string StateProvinceCode { get; set; } = string.Empty;

    [Required]
    public string PostalCode { get; set; } = string.Empty;

    [Required]
    [StringLength(2, MinimumLength = 2)]
    public string CountryCode { get; set; } = string.Empty;
}

public class UpsRateRequest
{
    public UpsAddress Shipper { get; set; } = new();
    public UpsAddress? ShipFrom { get; set; }
    public UpsAddress ShipTo { get; set; } = new();

    [Required]
    public string ServiceCode { get; set; } = "03"; // UPS Ground default

    [Required]
    public string PackagingType { get; set; } = "02"; // Customer supplied package

    [Range(0.1, 150)]
    public decimal PackageWeight { get; set; }

    public string WeightUnit { get; set; } = "LBS";

    public decimal? Length { get; set; }
    public decimal? Width { get; set; }
    public decimal? Height { get; set; }
    public string DimensionUnit { get; set; } = "IN";

    public bool ShipToResidential { get; set; }
}

public class UpsRateQuote
{
    public string ServiceCode { get; set; } = string.Empty;
    public string ServiceDescription { get; set; } = string.Empty;
    public decimal TotalCharge { get; set; }
    public string CurrencyCode { get; set; } = string.Empty;
    public string? GuaranteedDelivery { get; set; }
    public IReadOnlyList<string> Warnings { get; set; } = Array.Empty<string>();
}
