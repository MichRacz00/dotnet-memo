using System.Text.RegularExpressions;
using MemoApp.Config;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace MemoApp.Security;

public static class AuthenticationExtensions
{
    public const string LoginPath = "/oauth2/authorization/azure";
    public const string LogoutPath = "/logout";
    public const string DefaultSuccessUrl = "/dashboard";

    private static readonly string[] ProtectedPrefixes = ["/memo", "/boards", "/dashboard", "/ui"];

    /// <summary>Entra ID (multi-tenant + personal accounts) OpenID Connect login with a cookie session.</summary>
    public static IServiceCollection AddEntraAuthentication(this IServiceCollection services)
    {
        services.AddValidatedOptions<AzureAdOptions>(AzureAdOptions.Section);

        services
            .AddAuthentication(options =>
            {
                options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme;
            })
            .AddCookie(options => options.Cookie.HttpOnly = true)
            .AddOpenIdConnect(options =>
            {
                options.ResponseType = OpenIdConnectResponseType.Code;
                options.CallbackPath = "/login/oauth2/code";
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

        // Tenant, client credentials and logout redirect come from the validated AzureAd options.
        services.AddOptions<OpenIdConnectOptions>(OpenIdConnectDefaults.AuthenticationScheme)
            .Configure<IOptions<AzureAdOptions>>((options, azureAd) =>
            {
                var ad = azureAd.Value;
                options.Authority = $"https://login.microsoftonline.com/{ad.TenantId}/v2.0";
                options.ClientId = ad.ClientId;
                options.ClientSecret = ad.ClientSecret;
                options.SignedOutRedirectUri = ad.PostLogoutRedirectUri;
            });

        return services;
    }
    // Multi-tenant authority: the issuer carries the signing-in user's tenant id.
    private static string ValidateEntraIssuer(string issuer, Microsoft.IdentityModel.Tokens.SecurityToken token,
        Microsoft.IdentityModel.Tokens.TokenValidationParameters parameters)
    {
        if (Regex.IsMatch(issuer, @"^https://login\.microsoftonline\.com/[0-9a-fA-F-]{36}/v2\.0$")) return issuer;
        throw new Microsoft.IdentityModel.Tokens.SecurityTokenInvalidIssuerException($"Invalid issuer: {issuer}");
    }

    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet(LoginPath, () => Results.Challenge(
            new AuthenticationProperties { RedirectUri = DefaultSuccessUrl },
            [OpenIdConnectDefaults.AuthenticationScheme]));

        app.MapGet(LogoutPath, (IOptions<AzureAdOptions> azureAd) => Results.SignOut(
            new AuthenticationProperties
            {
                RedirectUri = azureAd.Value.PostLogoutRedirectUri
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
