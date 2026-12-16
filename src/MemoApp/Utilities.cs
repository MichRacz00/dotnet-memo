using System.Security.Claims;

namespace MemoApp;

public static class Utilities
{
    private static readonly string[] ClaimKeys = ["sub", "aud", "ver", "iss", "name", "oid", "preferred_username"];

    /// <summary>Takes a subset of ID token claims as key/value pairs for the UI.</summary>
    public static Dictionary<string, string> FilterClaims(ClaimsPrincipal principal)
    {
        var filtered = new Dictionary<string, string>();
        foreach (var key in ClaimKeys)
        {
            var claim = principal.FindFirst(key);
            if (claim is not null) filtered[key] = claim.Value;
        }
        return filtered;
    }

    public static string? GetUserId(ClaimsPrincipal principal) =>
        FilterClaims(principal).GetValueOrDefault("oid");
}
