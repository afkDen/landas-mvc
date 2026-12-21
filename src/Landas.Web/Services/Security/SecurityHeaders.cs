using Landas.Web.Services.Map;

namespace Landas.Web.Services.Security;

/// <summary>Adds the headers that tell the browser what these pages may load and share.</summary>
public static class SecurityHeaders
{
    /// <summary>Where the prepared map files are published.</summary>
    private const string MapData = " https://afkden.github.io";

    public static IApplicationBuilder UseSecurityHeaders(this WebApplication app)
    {
        var contentSecurityPolicy = BuildContentSecurityPolicy(
            app.Environment, hasLocalMap: app.Services.GetRequiredService<LocalMapData>().Folder is not null);
        return app.Use((context, next) =>
        {
            var headers = context.Response.Headers;
            headers.ContentSecurityPolicy = contentSecurityPolicy;
            headers.XContentTypeOptions = "nosniff";
            headers.XFrameOptions = "DENY";
            headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
            headers["Cross-Origin-Opener-Policy"] = "same-origin";
            headers["Permissions-Policy"] =
                "geolocation=(self), camera=(self), microphone=(self), payment=(), usb=(), serial=(), bluetooth=()";

            if (context.Request.Path.StartsWithSegments("/h"))
            {
                // A shared walk's address must not reach other sites, search engines or a cache.
                headers["Referrer-Policy"] = "no-referrer";
                headers["X-Robots-Tag"] = "noindex, nofollow";
                headers.CacheControl = "no-store";
            }
            else if (context.Request.Path == "/app/sw.js")
            {
                // The service worker lives with the other built files and serves the whole site.
                headers["Service-Worker-Allowed"] = "/";
            }
            else if (context.Request.Path.StartsWithSegments("/api"))
            {
                headers.CacheControl = "no-store";
                headers["Cross-Origin-Resource-Policy"] = "same-origin";
            }

            return next(context);
        });
    }

    private static string BuildContentSecurityPolicy(IHostEnvironment environment, bool hasLocalMap)
    {
        // With its own copy of the map, the app asks no other address for it.
        var mapData = hasLocalMap ? "" : MapData;

        // Visual Studio and "dotnet watch" refresh the page over their own local port.
        var refresh = environment.IsDevelopment() ? " http://localhost:* ws://localhost:* wss://localhost:*" : "";
        string[] rules =
        [
            "default-src 'self'",
            "script-src 'self' 'wasm-unsafe-eval'",
            "worker-src 'self' blob:",
            $"connect-src 'self'{mapData}{refresh}",
            $"img-src 'self' data: blob:{mapData}",
            "font-src 'self'",
            "style-src 'self'",
            "manifest-src 'self'",
            "media-src 'self'",
            "object-src 'none'",
            "base-uri 'none'",
            "form-action 'self'",
            "frame-ancestors 'none'"
        ];
        return string.Join("; ", rules);
    }
}
