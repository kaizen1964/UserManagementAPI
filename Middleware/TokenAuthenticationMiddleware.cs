using Microsoft.AspNetCore.Http;

namespace UserManagementAPI.Middleware;

public class TokenAuthenticationMiddleware
{
    private readonly RequestDelegate _next;
    private readonly string _expectedToken;

    public TokenAuthenticationMiddleware(RequestDelegate next, IConfiguration configuration)
    {
        _next = next;
        // Handle auth-token from appsettings.json, fallback to a hardcoded dev-token if not set
        _expectedToken = configuration["Authentication:StaticToken"] ?? "SuperSecretDevToken123";
    }

    public async Task InvokeAsync(HttpContext context)
    {
        // Exclude OpenAPI/Swagger from the token requirement so documentation is still available
        if (context.Request.Path.StartsWithSegments("/openapi"))
        {
            await _next(context);
            return;
        }

        // Step 1: Check if Authorization header exists
        if (!context.Request.Headers.TryGetValue("Authorization", out var authHeader))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new { Error = "Missing Authorization header. Use 'Bearer <your_token>'." });
            return;
        }

        // Step 2: Validate format (e.g., "Bearer <token>")
        var tokenHeaderValue = authHeader.ToString();
        if (!tokenHeaderValue.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new { Error = "Invalid format. Expected 'Bearer <your_token>'." });
            return;
        }

        // Step 3: Extract the token itself and compare
        var token = tokenHeaderValue.Substring("Bearer ".Length).Trim();
        
        if (token != _expectedToken)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new { Error = "Invalid token." });
            return;
        }

        // Token is valid, continue down the request pipeline
        await _next(context);
    }
}
