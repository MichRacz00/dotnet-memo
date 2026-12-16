using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace MemoApp.Security;

public static class AuthenticationExtensions
{
    public const string LoginPath = "/oauth2/authorization/azure";
    public const string LogoutPath = "/logout";
    public const string DefaultSuccessUrl = "/dashboard";

    private static readonly string[] ProtectedPrefixes = ["/memo", "/dashboard", "/ui"];

    /// <summary>Entra ID (multi-tenant + personal accounts) OpenID Connect login with a cookie session.</summary>
    public static void AddEntraAuthentication(this WebApplicationBuilder builder)
    {
        var config = builder.Configuration;
        var tenant = config["spring.cloud.azure.active-directory.profile.tenant-id"] ?? "common";
        var postLogoutRedirectUri = config["spring.cloud.azure.active-directory.post-logout-redirect-uri"];

        builder.Services
            .AddAuthentication(options =>
            {
                options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme;
            })
            .AddCookie(options =>
            {
                // Browser navigations are redirected to the IdP; never to a local login page.
                options.Cookie.HttpOnly = true;
                options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            })
            .AddOpenIdConnect(options =>
            {
                options.Authority = $"https://login.microsoftonline.com/{tenant}/v2.0";
                options.ClientId = config["spring.cloud.azure.active-directory.credential.client-id"];
                options.ClientSecret = config["spring.cloud.azure.active-directory.credential.client-secret"];
                options.ResponseType = OpenIdConnectResponseType.Code;
                options.CallbackPath = "/login/oauth2/code";
                options.SignedOutRedirectUri = postLogoutRedirectUri ?? "/";
                options.Scope.Clear();
                options.Scope.Add("openid");
                options.Scope.Add("profile");
                options.SaveTokens = false;
                // Keep raw claim names ("oid", "name", ...) instead of the legacy WS-* URIs.
                options.MapInboundClaims = false;
                options.TokenValidationParameters.NameClaimType = "name";
                options.TokenValidationParameters.IssuerValidator = ValidateEntraIssuer;

                options.Events.OnRedirectToIdentityProvider = ctx =>
                {
                    if (ctx.ProtocolMessage.RequestType == OpenIdConnectRequestType.Authentication)
                    {
                        ctx.Properties.RedirectUri = DefaultSuccessUrl;
                    }
                    return Task.CompletedTask;
                };
            });
    }

    // Multi-tenant authority: the issuer carries the signing-in user's tenant id.
    private static string ValidateEntraIssuer(string issuer, Microsoft.IdentityModel.Tokens.SecurityToken token,
        Microsoft.IdentityModel.Tokens.TokenValidationParameters parameters)
    {
        if (Regex.IsMatch(issuer, @"^https://login\.microsoftonline\.com/[0-9a-fA-F-]{36}/v2\.0$")) return issuer;
        throw new Microsoft.IdentityModel.Tokens.SecurityTokenInvalidIssuerException($"Invalid issuer: {issuer}");
    }

    public static void MapAuthEndpoints(this IEndpointRouteBuilder app, IConfiguration config)
    {
        app.MapGet(LoginPath, () => Results.Challenge(
            new AuthenticationProperties { RedirectUri = DefaultSuccessUrl },
            [OpenIdConnectDefaults.AuthenticationScheme]));

        app.MapGet(LogoutPath, () => Results.SignOut(
            new AuthenticationProperties
            {
                RedirectUri = config["spring.cloud.azure.active-directory.post-logout-redirect-uri"] ?? "/"
            },
            [CookieAuthenticationDefaults.AuthenticationScheme, OpenIdConnectDefaults.AuthenticationScheme]));
    }

    /// <summary>Static files under /dashboard require authentication, like the other protected prefixes.</summary>
    public static void UseProtectedPaths(this IApplicationBuilder app) =>
        app.Use(async (ctx, next) =>
        {
            var protectedPath = ProtectedPrefixes.Any(p => ctx.Request.Path.StartsWithSegments(p));
            if (protectedPath && ctx.User.Identity?.IsAuthenticated != true)
            {
                await ctx.ChallengeAsync();
                return;
            }
            await next();
        });
}
