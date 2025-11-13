# UPS Shipping Calculator

## Purpose

The UPS Shipping Calculator is an ASP.NET Core MVC application that lets users estimate parcel shipping costs by calling the UPS Rating API. It combines a guided UI, service integration, and OpenTelemetry instrumentation so developers can prototype rate lookups, validate UPS connectivity, and observe request performance.

## High-Level Features

- MVC front end with a form-driven experience for entering shipper, destination, package, and service details.
- UPS integration that acquires OAuth tokens, submits rating requests, parses responses, and surfaces quotes to users.
- OpenTelemetry tracing and metrics covering the controller, HTTP client calls, and UPS-specific operations.
- Configurable fake data provider for offline development or demos without live UPS credentials.
- Automated unit tests (xUnit) with stubbed `HttpClient` handlers validating service behavior.

## Solution Structure

```text
ups_shipping_calc.sln
├── ups_shipping_calc/                # Web application (ASP.NET Core MVC)
│   ├── Controllers/                  # MVC controllers (Rates, Home)
│   ├── Models/                       # View models and UPS DTOs
│   ├── Options/                      # Strongly-typed configuration (`UpsOptions`)
│   ├── Services/                     # UPS integration + fake provider
│   ├── Views/                        # Razor views for the Rates experience
│   └── Program.cs                    # Application bootstrap & DI setup
└── ups_shipping_calc.Tests/          # xUnit test project
    └── UpsRatingServiceTests.cs      # Unit tests for the rating service
```

## Application Flow

1. **User Interaction** – `RatesController` renders the form (`Views/Rates/Index.cshtml`) and accepts submissions.
2. **Request Mapping** – Form data is converted into `UpsRateRequest`, which contains shipper, destination, service, packaging, and package weight details.
3. **Service Dispatch** – `IUpsRatingService` resolves via DI:
   - `UpsRatingService` (real UPS integration) when `UpsOptions.UseFakeRates == false`.
   - `FakeUpsRatingService` (mock quotes) when the flag is set to `true`.
4. **Real Integration** – `UpsRatingService` uses named `HttpClient` instances:
   - `UpsOAuth` retrieves and caches OAuth tokens in `IMemoryCache`.
   - `UpsApi` posts rate requests, parses quote responses, and raises `UpsApiException` for failures.
5. **Instrumentation** – The service emits tracing spans and metrics via `ActivitySource` & `Meter`, automatically exported to the console when the environment is Development.
6. **Response Rendering** – Quotes (or validation/exception messages) are presented back to the user on the same page.

## Configuration

### Required Settings

Located in `appsettings.json` (or environment-specific overrides).

```json
"Ups": {
  "ClientId": "<UPS Client ID>",
  "ClientSecret": "<UPS Client Secret>",
  "BaseUrl": "https://wwwcie.ups.com",
  "OAuthUrl": "https://wwwcie.ups.com",
  "AccountNumber": "<Optional Account Number>",
  "CustomerContext": "UPS Rate Request",
  "UseFakeRates": false
}
```

> **Security tip:** move secrets into [User Secrets](https://learn.microsoft.com/aspnet/core/security/app-secrets) or environment variables for anything beyond local prototyping.

### Fake Data Toggle

`appsettings.Development.json` enables fake data by default:

```json
"Ups": {
  "UseFakeRates": true
}
```

Set to `false` (or remove) when you are ready to call UPS for real.

### Useful Environment Variables

- `ASPNETCORE_ENVIRONMENT` – Controls environment-specific settings (`Development` enables fake data and OpenTelemetry console exporters).
- `OTEL_DOTNET_AUTO_STARTUP_HOOKS_ENABLED` or other OpenTelemetry env vars if you extend instrumentation.

## Running the Application

1. **Prerequisites**
   - .NET 8 SDK
   - UPS API credentials (unless using mock data)

2. **Restore & Build**

   ```powershell
   dotnet restore
   dotnet build
   ```

3. **Run**

   ```powershell
   dotnet run --project ups_shipping_calc
   ```

   Navigate to `https://localhost:5001` (or the port shown at startup).

## Testing

- Test project: `ups_shipping_calc.Tests`
- Framework: xUnit + `Microsoft.NET.Test.Sdk`
- Run all tests:

  ```powershell
  dotnet test ups_shipping_calc.Tests\ups_shipping_calc.Tests.csproj
  ```

- Tests rely on stubbed `HttpClient` handlers—no external network calls occur.
- Warnings like `MSB3026` may appear when copying locked files; rerunning usually succeeds. Suppress by adding `DisableCopyProjectLockFileUniverse=true` if it becomes distracting.

## Observability with OpenTelemetry

- Traces: `UpsRatingService` emits spans named `UpsRatingService.GetRatesAsync` with tags for HTTP response codes, request metadata, and errors.
- Metrics: Includes runtime metrics plus custom counters from `UpsRatingService.MeterName`.
- Exporters: Console in Development; add OTLP/Jaeger exporters in `Program.cs` when integrating with observability platforms.

## Extending the Application

- **Additional Services** – Add more UPS service codes or business logic in `RatesController` and `RateRequestViewModel`.
- **Validation** – Enhance client/server-side validation for package dimensions, weight units, etc.
- **Caching Layer** – Persist successful quotes or responses using a distributed cache or database.
- **Error Handling** – Plug in custom middleware or view components for richer error experiences.
- **Instrumentation** – Emit additional spans or metrics around controller actions, view rendering, or token caching.

## Developer Recipes

- **Switch Between Real & Fake Data** – Update the `UseFakeRates` flag at runtime via configuration reload or environment variables (hot reload friendly).
- **Add New Tests** – Follow the pattern in `UpsRatingServiceTests` to stub new HTTP behaviors (success, error, timeout).
- **Refit Settings** – If you need to test against UPS production, override `BaseUrl` / `OAuthUrl` values per environment.
- **Deployment** – Before deploying, ensure fake data is disabled, secrets are externalized, and telemetry exporters point to production observability backends.

## Troubleshooting

- **401 Unauthorized** – Confirm UPS credentials, scopes, and that clock skew is acceptable. Token retrieval logs are surfaced via OpenTelemetry spans.
- **Null Quotes** – Check the UPS response payload; `UpsApiException` message includes UPS error messages when available.
- **Instrumentation Exceptions** – If `AddAspNetCoreInstrumentation` fails during startup, ensure the OpenTelemetry packages align with the target framework (tested with OpenTelemetry 1.14/1.13 on .NET 8).

## Next Steps for Contributors

1. Integrate proper secret management (Azure Key Vault, AWS Secrets Manager, Vault, etc.).
2. Add integration tests that spin up `WebApplicationFactory` instances for end-to-end validation.
3. Extend `FakeUpsRatingService` to simulate various service levels, transit times, and error scenarios.
4. Wire OTLP/Jaeger exporters to push telemetry into your observability stack.
5. Containerize the app for consistent deployment, applying configuration via environment variables.

## License

This project is released under the MIT License. See the `LICENSE` file for the full terms granting free use, modification, and distribution.

Feel free to fork the repository and continue building on the solid foundation already in place. Happy shipping!
