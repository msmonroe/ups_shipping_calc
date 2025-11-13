namespace ups_shipping_calc.Options;

public class UpsOptions
{
    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;
    public string BaseUrl { get; set; } = "https://onlinetools.ups.com";
    public string OAuthUrl { get; set; } = "https://onlinetools.ups.com";
    public string AccountNumber { get; set; } = string.Empty;
    public string CustomerContext { get; set; } = "Rating API";
    public bool UseFakeRates { get; set; }
}
