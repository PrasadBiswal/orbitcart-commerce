using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Orbitcart.BuildingBlocks.Telemetry;

public static class TelemetryExtensions
{
    /// <summary>Custom business meters in services must start with this prefix to be exported.</summary>
    public const string MeterPrefix = "Orbitcart.";

    public static WebApplicationBuilder AddServiceTelemetry(this WebApplicationBuilder builder, string serviceName)
    {
        // OTLP export is switched on by the standard env var (set in the cluster, pointing at the OTel Collector)
        var useOtlp = !string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]);
        var serviceVersion = builder.Configuration["SERVICE_VERSION"] ?? "local";

        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource
                .AddService(serviceName, serviceVersion: serviceVersion)
                .AddAttributes([new("deployment.environment.name", builder.Environment.EnvironmentName)]))
            .WithTracing(tracing =>
            {
                tracing
                    .AddAspNetCoreInstrumentation(options => options.Filter = context => !IsPlatformPath(context.Request.Path))
                    .AddHttpClientInstrumentation();
                if (useOtlp)
                {
                    tracing.AddOtlpExporter();
                }
            })
            .WithMetrics(metrics =>
            {
                metrics
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddRuntimeInstrumentation()
                    .AddMeter(MeterPrefix + "*")
                    .AddPrometheusExporter();
                if (useOtlp)
                {
                    metrics.AddOtlpExporter();
                }
            });

        return builder;
    }

    // Health probes and metric scrapes would drown real traffic in traces
    private static bool IsPlatformPath(PathString path) =>
        path.StartsWithSegments("/health") || path.StartsWithSegments("/metrics");
}
