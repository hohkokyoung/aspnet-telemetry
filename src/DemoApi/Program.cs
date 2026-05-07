using DemoApi.Services;
using DemoApi.Telemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

var builder = WebApplication.CreateBuilder(args);

// ── Services ──────────────────────────────────────────────────────────────────
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new() { Title = "Demo API", Version = "v1" });
    var xmlPath = Path.Combine(AppContext.BaseDirectory, "DemoApi.xml");
    if (File.Exists(xmlPath))
        c.IncludeXmlComments(xmlPath, true);
});

builder.Services.AddScoped<WeatherService>();
builder.Services.AddScoped<ProductService>();
builder.Services.AddSingleton<OrderService>();

// HttpClient for fan-out simulation — points back at itself
builder.Services.AddHttpClient("self");

// ── OpenTelemetry ─────────────────────────────────────────────────────────────
var otlpEndpoint = builder.Configuration["Otlp:Endpoint"] ?? "http://localhost:4317";

var resourceBuilder = ResourceBuilder.CreateDefault()
    .AddService(
        serviceName: AppTelemetry.ServiceName,
        serviceVersion: AppTelemetry.ServiceVersion)
    .AddAttributes(new Dictionary<string, object>
    {
        ["deployment.environment"] = builder.Environment.EnvironmentName.ToLowerInvariant(),
        ["host.name"] = Environment.MachineName,
    });

builder.Services
    .AddOpenTelemetry()
    .WithTracing(tracing => tracing
        .SetResourceBuilder(resourceBuilder)
        .AddSource(AppTelemetry.ServiceName)         // custom spans
        .AddAspNetCoreInstrumentation(o =>
        {
            o.RecordException = true;
            o.Filter = ctx => ctx.Request.Path != "/health" && ctx.Request.Path != "/metrics";
        })
        .AddHttpClientInstrumentation()
        .AddOtlpExporter(o => o.Endpoint = new Uri(otlpEndpoint)))

    .WithMetrics(metrics => metrics
        .SetResourceBuilder(resourceBuilder)
        .AddMeter(AppTelemetry.ServiceName)           // custom meters
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddRuntimeInstrumentation()
        // /metrics endpoint for Prometheus scraping
        .AddPrometheusExporter()
        .AddOtlpExporter(o => o.Endpoint = new Uri(otlpEndpoint)));

// Logs via OTLP (collector → Loki)
builder.Logging
    .AddOpenTelemetry(logging =>
    {
        logging.SetResourceBuilder(resourceBuilder);
        logging.IncludeFormattedMessage = true;
        logging.IncludeScopes = true;
        logging.ParseStateValues = true;
        logging.AddOtlpExporter(o => o.Endpoint = new Uri(otlpEndpoint));
    });

// ── App ───────────────────────────────────────────────────────────────────────
var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "Demo API v1");
    c.RoutePrefix = string.Empty; // serve Swagger UI at root
});

app.UseRouting();

// Prometheus pull endpoint
app.MapPrometheusScrapingEndpoint("/metrics");

app.MapControllers();

app.Run();
