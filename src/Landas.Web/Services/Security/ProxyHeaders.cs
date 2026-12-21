using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace Landas.Web.Services.Security;

/// <summary>Reads the visitor's address and scheme from a proxy in front of the app.</summary>
public static class ProxyHeaders
{
    /// <summary>
    /// Off unless <c>ForwardedHeaders:KnownProxies</c> lists the proxy. Anyone can send these headers, so without a known
    /// proxy they would let a visitor choose their own address and walk around every limit.
    /// </summary>
    public static IApplicationBuilder UseKnownProxies(this IApplicationBuilder app, IConfiguration configuration)
    {
        var proxies = configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [];
        if (proxies.Length == 0)
        {
            return app;
        }

        var options = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto };
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
        foreach (var proxy in proxies)
        {
            options.KnownProxies.Add(IPAddress.Parse(proxy));
        }

        return app.UseForwardedHeaders(options);
    }
}
