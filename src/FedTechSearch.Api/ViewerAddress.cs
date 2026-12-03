using System.Net;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;

/// <summary>
/// Behind CloudFront and a load balancer, X-Forwarded-For ends with a CloudFront edge address.
/// CloudFront can instead send the visitor's address in a header (CloudFront-Viewer-Address,
/// "ip:port"). When Proxy:ViewerAddressHeader names that header, requests that arrive from a
/// trusted network (the load balancer inside the VPC) use it as the client address, so rate limits
/// and the feedback hash see the visitor. The load balancer only forwards requests that carry
/// CloudFront's secret origin header, so the value can't be set by someone bypassing CloudFront.
/// </summary>
public static class ViewerAddress
{
    /// <summary>Parses "198.51.100.10:46532", "[2001:db8::1]:443" or "2001:db8::1:443".</summary>
    public static IPAddress? Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var text = value.Trim();
        if (text.StartsWith('['))
            return IPEndPoint.TryParse(text, out var bracketed) ? bracketed.Address : null;

        // Without brackets the port is whatever follows the last colon (IPv4 or IPv6 alike).
        var colon = text.LastIndexOf(':');
        if (colon <= 0 || !int.TryParse(text[(colon + 1)..], out _)) return IPAddress.TryParse(text, out var bare) ? bare : null;
        return IPAddress.TryParse(text[..colon], out var address) ? address : null;
    }

    public static IApplicationBuilder UseViewerAddress(this IApplicationBuilder app, string? headerName)
    {
        if (string.IsNullOrWhiteSpace(headerName)) return app;
        var trusted = app.ApplicationServices.GetRequiredService<IOptions<ForwardedHeadersOptions>>().Value.KnownIPNetworks;
        return app.Use(async (context, next) =>
        {
            var remote = context.Connection.RemoteIpAddress;
            if (remote is not null && trusted.Any(n => n.Contains(remote.IsIPv4MappedToIPv6 ? remote.MapToIPv4() : remote))
                && Parse(context.Request.Headers[headerName].ToString()) is { } viewer)
            {
                context.Connection.RemoteIpAddress = viewer;
            }
            await next(context);
        });
    }
}
