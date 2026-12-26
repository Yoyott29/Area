using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;

namespace Area.Api.Auth;

public static class AuthSetup
{
    /// <summary>Registers TokenService and checks the "Authorization: Bearer" header of every request.</summary>
    public static IServiceCollection AddAreaAuth(this IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration.GetSection(JwtOptions.Section).Get<JwtOptions>() ?? new JwtOptions();
        var key = TokenService.CreateKey(options.Secret);
        services.AddSingleton(new TokenService(options, key));
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<LoginHandoffs>();
        services.Configure<AccountMailOptions>(configuration.GetSection(AccountMailOptions.Section));
        services.AddSingleton<IAccountMailer, SmtpAccountMailer>();
        // A factory: hosts without a database (the OpenAPI tests) have no AreaDb to validate it against.
        services.AddScoped(provider => ActivatorUtilities.CreateInstance<EmailConfirmations>(provider));

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(jwt =>
            {
                // Keep "sub" as is (no .NET claim URI).
                jwt.MapInboundClaims = false;
                jwt.TokenValidationParameters = new TokenValidationParameters
                {
                    // Same values as TokenService.Issue, anything else gets 401.
                    IssuerSigningKey = key,
                    ValidIssuer = options.Issuer,
                    ValidAudience = options.Audience,
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    // Expired tokens are refused, with 30 s of clock tolerance.
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = JwtRegisteredClaimNames.Sub,
                };
            });
        services.AddAuthorization();
        return services;
    }

    public const string BearerScheme = "Bearer";

    /// <summary>Marks the protected routes in the OpenAPI document (lock + "Authorize" button).</summary>
    public static OpenApiOptions AddBearerDocument(this OpenApiOptions options)
    {
        options.AddDocumentTransformer((document, _, _) =>
        {
            document.Components ??= new OpenApiComponents();
            document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
            document.Components.SecuritySchemes[BearerScheme] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                Description = "The access token returned by POST /auth/login.",
            };
            return Task.CompletedTask;
        });

        // Only routes with RequireAuthorization() get the lock.
        options.AddOperationTransformer((operation, context, _) =>
        {
            if (context.Description.ActionDescriptor.EndpointMetadata.OfType<IAuthorizeData>().Any())
            {
                operation.Security ??= [];
                operation.Security.Add(new OpenApiSecurityRequirement
                {
                    [new OpenApiSecuritySchemeReference(BearerScheme, context.Document)] = [],
                });
            }
            return Task.CompletedTask;
        });
        return options;
    }

    /// <summary>The logged-in user's id, read from the token's "sub" claim.</summary>
    public static Guid? UserId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(JwtRegisteredClaimNames.Sub), out var id) ? id : null;
}
