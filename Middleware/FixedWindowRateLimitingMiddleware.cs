using System.Collections.Concurrent;

namespace UserManagementAPI.Middleware;

public class FixedWindowRateLimitingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly int _maxRequests;
    private readonly TimeSpan _windowSize;

    // Thread-safe dictionary to maintain statistics per client (IP)
    private static readonly ConcurrentDictionary<string, ClientWindowStats> _clients = new();

    public FixedWindowRateLimitingMiddleware(RequestDelegate next, IConfiguration configuration)
    {
        _next = next;
        
        // Fetch settings from configuration with fallback values
        // For example: Max 5 calls per 10 seconds
        _maxRequests = configuration.GetValue<int>("RateLimiting:MaxRequests", 5);
        _windowSize = TimeSpan.FromSeconds(configuration.GetValue<int>("RateLimiting:WindowSizeSeconds", 10));
    }

    public async Task InvokeAsync(HttpContext context)
    {
        // Exclude OpenAPI/Swagger from the restrictions
        if (context.Request.Path.StartsWithSegments("/openapi"))
        {
            await _next(context);
            return;
        }

        // Use IP address to identify the client, or fallback to "unknown"
        var clientIp = context.Connection.RemoteIpAddress?.ToString() ?? "unknown_ip";

        var stats = _clients.GetOrAdd(clientIp, _ => new ClientWindowStats 
        { 
            WindowStartTime = DateTime.UtcNow, 
            Count = 0 
        });

        lock (stats)
        {
            var now = DateTime.UtcNow;

            // If the current time window is over, start a new window
            if (now - stats.WindowStartTime >= _windowSize)
            {
                stats.WindowStartTime = now;
                stats.Count = 0;
            }

            // Check if the client has exceeded the limit in the current window
            if (stats.Count >= _maxRequests)
            {
                // Calculate how many seconds the client needs to wait
                var retryAfter = Math.Ceiling((_windowSize - (now - stats.WindowStartTime)).TotalSeconds);
                
                context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                context.Response.Headers.RetryAfter = retryAfter.ToString();
                
                // Return an error message immediately without continuing the pipeline
                var response = new 
                { 
                    Error = "Too many requests. Please try again later.", 
                    RetryAfterSeconds = retryAfter 
                };
                
                // Run this as a Task to avoid blocking the lock (we can safely release it and write)
                context.Response.WriteAsJsonAsync(response);
                return;
            }

            // Increment the counter for this time window
            stats.Count++;
        }

        // Continue to the next step in the pipeline
        await _next(context);
    }

    // Inner class to keep track of the window and the number of calls
    private class ClientWindowStats
    {
        public DateTime WindowStartTime { get; set; }
        public int Count { get; set; }
    }
}
