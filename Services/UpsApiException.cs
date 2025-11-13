namespace ups_shipping_calc.Services;

public sealed class UpsApiException : Exception
{
    public UpsApiException(string message) : base(message)
    {
    }

    public UpsApiException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
