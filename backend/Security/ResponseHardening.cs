namespace MiniERP.Security;

/// <summary>Protect responses independently of individual controller attributes.</summary>
public static class ResponseHardening
{
    public static IApplicationBuilder UseResponseHardening(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            // Apply last, even to authentication failures, validation errors and
            // error-handler responses. Keep public CSS/JS/image caching untouched.
            context.Response.OnStarting(() =>
            {
                var headers = context.Response.Headers;
                headers["X-Content-Type-Options"] = "nosniff";
                headers["X-Frame-Options"] = "DENY";
                headers["Referrer-Policy"] = "no-referrer";
                headers["Content-Security-Policy"] = "frame-ancestors 'none'; base-uri 'self'; object-src 'none'";

                if (context.Request.Path.StartsWithSegments("/api") ||
                    context.Request.Path.StartsWithSegments("/health") ||
                    context.Response.ContentType?.StartsWith("text/html", StringComparison.OrdinalIgnoreCase) == true)
                {
                    headers.CacheControl = "no-store";
                    headers["Pragma"] = "no-cache";
                    headers["Expires"] = "0";
                }

                return Task.CompletedTask;
            });
            await next(context);
        });

    // The built-in handler logs failures on the server. Never return exceptions,
    // stack traces, SQL or connection details to the browser.
    public static IApplicationBuilder UseSafeExceptionHandling(this IApplicationBuilder app) =>
        app.UseExceptionHandler(handler => handler.Run(context =>
            Results.Problem(statusCode: StatusCodes.Status500InternalServerError,
                title: "Gabim i shërbimit",
                detail: "Shërbimi nuk është i disponueshëm. Kontrolloni gjendjen dhe provoni përsëri.")
                .ExecuteAsync(context)));
}
