using Microsoft.Extensions.Options;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using ups_shipping_calc.Options;
using ups_shipping_calc.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<UpsOptions>(builder.Configuration.GetSection("Ups"));
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient("UpsOAuth");
builder.Services.AddHttpClient("UpsApi");
builder.Services.AddScoped<UpsRatingService>();
builder.Services.AddScoped<FakeUpsRatingService>();
builder.Services.AddScoped<IUpsRatingService>(sp =>
{
    var options = sp.GetRequiredService<IOptions<UpsOptions>>().Value;
    if (options.UseFakeRates)
    {
        return sp.GetRequiredService<FakeUpsRatingService>();
    }

    return sp.GetRequiredService<UpsRatingService>();
});
builder.Services.AddControllersWithViews();

var serviceVersion = typeof(Program).Assembly.GetName().Version?.ToString() ?? "1.0.0";

builder.Services
    .AddOpenTelemetry()
    .ConfigureResource(resource =>
        resource.AddService("ups-shipping-calc", serviceVersion: serviceVersion))
    .WithTracing(tracerProviderBuilder =>
    {
        tracerProviderBuilder
            .AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation()
            .AddSource(UpsRatingService.ActivitySourceName);

        if (builder.Environment.IsDevelopment())
        {
            tracerProviderBuilder.AddConsoleExporter();
        }
    })
    .WithMetrics(metricProviderBuilder =>
    {
        metricProviderBuilder
            .AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation()
            .AddRuntimeInstrumentation()
            .AddMeter(UpsRatingService.MeterName);

        if (builder.Environment.IsDevelopment())
        {
            metricProviderBuilder.AddConsoleExporter();
        }
    });

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();

app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Rates}/{action=Index}/{id?}");


app.Run();
