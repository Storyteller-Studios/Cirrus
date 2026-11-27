using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Cirrus.Network.Primitives;
using Cirrus.Network.Serialization;
using Cirrus.Network.Utilities;

namespace Cirrus.Network.EncryptionHandlers;

/// <summary>
/// Encryption handler using RawAPI pattern.
/// </summary>
internal sealed class RawApiHandler : IEncryptionHandler
{
    private static RawApiHandler? _current;
    /// <summary>
    /// Current singleton instance of the RawAPI handler.
    /// </summary>
    public static IEncryptionHandler Current => _current ??= new();

    private RawApiHandler()
    {
        // Hidden constructor method.
    }

    /// <summary>
    /// Handle request using RawAPI pattern.
    /// </summary>
    /// <param name="url">Url of the request.</param>
    /// <param name="method">Method of the request.</param>
    /// <param name="headers">Headers of the request.</param>
    /// <param name="body">Body of the request.</param>
    /// <param name="cookies">Cookies of the request.</param>
    /// <param name="_">Ignored parameter.</param>
    /// <returns>Updated request parameters.</returns>
    public EncryptedRequest HandleRequest(string url, HttpMethod method, Dictionary<string, string> headers,
        Dictionary<string, object> body, CookieCollection cookies, string? _ = null)
    {
        url = Regex.Replace(url, "\\w*api", "api");
        var requestBody = body.ToDictionary(k => k.Key, v=> v.Value.ToString()!);
        headers["User-Agent"] = UserAgents.Current[UserAgents.Platform.Desktop];
        return new(url, headers, requestBody);
    }
}