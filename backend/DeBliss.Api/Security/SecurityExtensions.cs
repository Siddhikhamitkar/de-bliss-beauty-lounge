using DeBliss.Application.Identity;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;

namespace DeBliss.Api.Security;

/// <summary>Policy names shared by the authorization registration and the controllers.</summary>
public static class AuthPolicies
{
    /// <summary>Owner-only surface: the future owner dashboard, reports, settings, user administration.</summary>
    public const string OwnerOnly = nameof(OwnerOnly);

    /// <summary>Day-to-day operations the front desk runs: calendar, customers, services, staff, billing.</summary>
    public const string Operational = nameof(Operational);

    /// <summary>
    /// A signed-in user reading or writing only their own staff record — the
    /// surface the future staff mobile app consumes.
    /// </summary>
    public const string StaffSelf = nameof(StaffSelf);

    /// <summary>
    /// A signed-in customer reading or writing only their own profile — the
    /// surface the customer website consumes. Identity comes from the token's
    /// customer link, never from request data.
    /// </summary>
    public const string CustomerSelf = nameof(CustomerSelf);
}

public static class SecurityExtensions
{
    public static IServiceCollection AddDeblissSecurity(this IServiceCollection services, IConfiguration configuration)
    {
        var issuer = new JwtTokenIssuer(configuration, TimeProvider.System);
        var revocations = new TokenRevocation();

        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                // Claims keep their short JWT names ("sub", "role") instead of the
                // mapped ClaimTypes URIs, so controllers read the same names the
                // issuer wrote.
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = false,
                    ValidateAudience = false,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = issuer.SigningKey(),
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = "sub",
                    RoleClaimType = "role",
                };
                // The SPA sends the same token in an HttpOnly cookie (set at login);
                // Swagger and script clients keep using the Authorization header.
                options.Events = new JwtBearerEvents
                {
                    OnMessageReceived = context =>
                    {
                        if (string.IsNullOrEmpty(context.Token) &&
                            context.Request.Cookies.TryGetValue(AuthToken.CookieName, out var cookie))
                        {
                            context.Token = cookie;
                        }

                        return Task.CompletedTask;
                    },
                    // A token presented after logout is rejected even though its
                    // signature and lifetime are still valid.
                    OnTokenValidated = async context =>
                    {
                        if (context.Principal?.FindFirst("jti")?.Value is { } tokenId &&
                            revocations.IsRevoked(tokenId))
                        {
                            context.Fail("The presented token has been revoked.");
                            return;
                        }

                        // Customer sessions end when the password is reset: the
                        // reset changes the user's security stamp, and a token
                        // carrying a different (or no) stamp is refused. Team
                        // tokens are not affected by this check.
                        if (context.Principal?.HasClaim(AuthClaimNames.Role, RoleNames.Customer) == true
                            && Guid.TryParse(context.Principal.FindFirst("sub")?.Value, out var userId))
                        {
                            var users = context.HttpContext.RequestServices
                                .GetRequiredService<DeBliss.Application.Identity.Ports.IUserRepository>();
                            var state = await users.GetSessionStateAsync(userId, context.HttpContext.RequestAborted);
                            var presented = context.Principal.FindFirst(AuthClaimNames.SecurityStamp)?.Value;

                            if (state is not { IsActive: true }
                                || (state.Value.SecurityStamp is { } current && current != presented))
                            {
                                context.Fail("The session ended when the account's password changed.");
                                return;
                            }
                        }

                        await CheckStaffAccessAsync(context);
                    },
                };
            });

        services.AddAuthorization(options =>
        {
            options.AddPolicy(
                AuthPolicies.OwnerOnly,
                policy => policy.RequireRole(RoleNames.Owner));
            options.AddPolicy(
                AuthPolicies.Operational,
                policy => policy.RequireRole(RoleNames.Owner, RoleNames.Receptionist));
            options.AddPolicy(
                AuthPolicies.StaffSelf,
                policy => policy.RequireAuthenticatedUser().AddRequirements(new StaffLinkRequirement()));
            options.AddPolicy(
                AuthPolicies.CustomerSelf,
                policy => policy.RequireAuthenticatedUser().AddRequirements(new CustomerLinkRequirement()));
        });

        services.AddSingleton<IAuthorizationHandler, StaffLinkHandler>();
        services.AddSingleton<IAuthorizationHandler, CustomerLinkHandler>();

        services.AddSingleton(issuer);
        services.AddSingleton(revocations);

        return services;
    }

    /// <summary>
    /// Deactivating a team member, switching their login off or resetting their
    /// password takes effect on the next request, not when the token runs out.
    /// A pure STAFF token is refused; an owner or reception token that also
    /// carries a staff link only loses the link, so the admin keeps working.
    /// </summary>
    private static async Task CheckStaffAccessAsync(TokenValidatedContext context)
    {
        var principal = context.Principal!;
        var staffClaim = principal.FindFirst(AuthClaimNames.StaffId);
        var roles = principal.FindAll(AuthClaimNames.Role).Select(claim => claim.Value).ToList();
        var isStaffOnly = roles.Count > 0 && roles.All(role => role == RoleNames.Staff);

        if (staffClaim is null && !isStaffOnly)
        {
            return;
        }

        var users = context.HttpContext.RequestServices
            .GetRequiredService<DeBliss.Application.Identity.Ports.IUserRepository>();
        var cancellation = context.HttpContext.RequestAborted;

        if (isStaffOnly && Guid.TryParse(principal.FindFirst("sub")?.Value, out var userId))
        {
            var state = await users.GetSessionStateAsync(userId, cancellation);
            var presented = principal.FindFirst(AuthClaimNames.SecurityStamp)?.Value;

            if (state is not { IsActive: true }
                || (state.Value.SecurityStamp is { } current && current != presented))
            {
                context.Fail("This staff login was switched off or its password changed.");
                return;
            }
        }

        if (staffClaim is not null
            && !(Guid.TryParse(staffClaim.Value, out var staffId)
                && await users.IsActiveStaffAsync(staffId, cancellation)))
        {
            if (isStaffOnly)
            {
                context.Fail("This team member is no longer active.");
                return;
            }

            staffClaim.Subject?.RemoveClaim(staffClaim);
        }
    }

    /// <summary>Advertises the bearer scheme on the OpenAPI document so Swagger's Authorize button works.</summary>
    public static Microsoft.Extensions.DependencyInjection.IServiceCollection AddDeblissOpenApi(this IServiceCollection services)
    {
        services.AddOpenApi(options =>
        {
            options.AddDocumentTransformer((document, _, _) =>
            {
                var scheme = new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.Http,
                    Scheme = "bearer",
                    BearerFormat = "JWT",
                    In = ParameterLocation.Header,
                    Description =
                        "Paste a token obtained from POST /api/auth/login, or sign in via the login endpoint " +
                        $"and use the {AuthToken.CookieName} cookie the response sets.",
                };

                var components = document.Components ??= new OpenApiComponents();
                components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
                components.SecuritySchemes["Bearer"] = scheme;
                var security = document.Security ??= [];
                security.Add(new OpenApiSecurityRequirement
                {
                    [new OpenApiSecuritySchemeReference("Bearer", document)] = [],
                });

                return Task.CompletedTask;
            });
        });

        return services;
    }
}
