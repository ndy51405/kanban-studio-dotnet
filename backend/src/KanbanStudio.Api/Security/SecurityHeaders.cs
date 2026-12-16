namespace KanbanStudio.Api.Security;

/// <summary>
/// Adds the browser security headers to every response: the API's JSON and the frontend's files alike.
/// </summary>
public static class SecurityHeaders
{
    /// <summary>
    /// Everything the frontend loads comes from this origin: the Vite build's scripts, styles, fonts and theme pictures,
    /// and the API (Gemini is called by the server, not the browser). Vite may inline small fonts and pictures as
    /// data: URIs. React and dnd-kit set styles through the DOM, which style-src does not restrict.
    /// </summary>
    public const string ContentSecurityPolicy =
        "default-src 'self'; " +
        "script-src 'self'; " +
        "style-src 'self'; " +
        "img-src 'self' data:; " +
        "font-src 'self' data:; " +
        "connect-src 'self'; " +
        "object-src 'none'; " +
        "base-uri 'self'; " +
        "form-action 'self'; " +
        "frame-ancestors 'none'";

    /// <summary>One year; subdomains are left out because the site runs on a shared run.app domain.</summary>
    public const string StrictTransportSecurity = "max-age=31536000";

    /// <summary>
    /// Sets the headers before the rest of the pipeline runs. HSTS goes only on HTTPS requests outside Development:
    /// Cloud Run ends TLS and says so in X-Forwarded-Proto, which UseForwardedHeaders turns into Request.IsHttps.
    /// </summary>
    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app, IHostEnvironment environment)
    {
        var sendHsts = !environment.IsDevelopment();
        return app.Use(async (context, next) =>
        {
            var headers = context.Response.Headers;
            headers.ContentSecurityPolicy = ContentSecurityPolicy;
            headers.XContentTypeOptions = "nosniff";
            headers.XFrameOptions = "DENY";
            headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
            if (sendHsts && context.Request.IsHttps)
            {
                headers.StrictTransportSecurity = StrictTransportSecurity;
            }
            await next();
        });
    }
}
