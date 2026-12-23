namespace Skojjt.Web.Components.Shared;

/// <summary>
/// The public address of the site, used for canonical links, the sitemap and social-media tags.
/// Configured as <c>PublicBaseUrl</c>; it is the same in every slot, unlike the slot-specific <c>CanonicalHostname</c>.
/// </summary>
public static class PublicSite
{
    public const string DefaultBaseUrl = "https://skojjt.scouterna.net";

    /// <summary>"https://skojjt.scouterna.net", without a trailing slash.</summary>
    public static string BaseUrl(IConfiguration configuration) =>
        (configuration["PublicBaseUrl"] is { Length: > 0 } url ? url : DefaultBaseUrl).TrimEnd('/');

    /// <summary>True when the request is for the public site itself, not staging, an azurewebsites.net name or localhost.</summary>
    public static bool IsPublicHost(IConfiguration configuration, string requestHost) =>
        Uri.TryCreate(BaseUrl(configuration), UriKind.Absolute, out var uri)
        && string.Equals(uri.Host, requestHost, StringComparison.OrdinalIgnoreCase);
}
