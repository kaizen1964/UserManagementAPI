using System.Collections.Concurrent;
using System.Diagnostics;

namespace UserManagementAPI.Middleware;

public class EndpointMetricsMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<EndpointMetricsMiddleware> _logger;
    
    // Thread-safe dictionary to store the number of calls and total time per endpoint
    private static readonly ConcurrentDictionary<string, EndpointStats> _metrics = new();

    public EndpointMetricsMiddleware(RequestDelegate next, ILogger<EndpointMetricsMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var stopwatch = Stopwatch.StartNew();

        // Run the next middleware in the pipeline
        await _next(context);

        stopwatch.Stop();

        // Identify the endpoint (e.g., "GET /users")
        var endpointKey = $"{context.Request.Method} {context.Request.Path}";
        var elapsedMs = stopwatch.Elapsed.TotalMilliseconds;

        // Update statistics in a thread-safe manner
        var stats = _metrics.AddOrUpdate(
            endpointKey,
            addValueFactory: _ => new EndpointStats { Count = 1, TotalMilliseconds = elapsedMs },
            updateValueFactory: (_, current) => 
            {
                current.Count++;
                current.TotalMilliseconds += elapsedMs;
                return current;
            }
        );

        var avgTime = stats.TotalMilliseconds / stats.Count;

        // Log the statistics
        _logger.LogInformation(
            "METRICS | Endpoint: {Endpoint} | Count: {Count} | Elapsed this request: {Elapsed:F2} ms | Avg elapsed: {Avg:F2} ms",
            endpointKey, stats.Count, elapsedMs, avgTime);
    }
    
    private class EndpointStats
    {
        public int Count { get; set; }
        public double TotalMilliseconds { get; set; }
    }
}
