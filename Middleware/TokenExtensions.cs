namespace StudentPortal.Diagnostics.Middleware;

public static class TokenExtensions
{
    public static IApplicationBuilder UseAccessToken(this IApplicationBuilder app, string validToken)
    {
        app.UseMiddleware<TokenMiddleware>(validToken);
        return app;
    }
}
