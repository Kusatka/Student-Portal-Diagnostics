namespace StudentPortal.Diagnostics.Middleware;

public class TokenMiddleware
{
    private readonly RequestDelegate _next;
    private readonly string _validToken;
    private readonly ILogger<TokenMiddleware> _logger;

    public TokenMiddleware(RequestDelegate next, string validToken, ILogger<TokenMiddleware> logger)
    {
        _next = next;
        _validToken = validToken;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var token = context.Request.Query["token"].ToString();

        if (string.IsNullOrEmpty(token) || token != _validToken)
        {
            _logger.LogWarning("Rejected secure request {Method} {Path}: invalid or missing token",
                context.Request.Method,
                context.Request.Path);

            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            context.Response.ContentType = "application/json; charset=utf-8";
            await context.Response.WriteAsJsonAsync(new
            {
                error = "Forbidden - Invalid or missing token",
                statusCode = StatusCodes.Status403Forbidden
            });
            return;
        }

        _logger.LogInformation("Accepted secure request {Method} {Path}",
            context.Request.Method,
            context.Request.Path);

        await _next(context);
    }
}
