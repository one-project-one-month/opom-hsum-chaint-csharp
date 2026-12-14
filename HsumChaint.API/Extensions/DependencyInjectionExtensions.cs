using HsumChaint.API.Authorization;
using HsumChaint.Shared.Authorization;
using Microsoft.AspNetCore.Authorization;
using FirebaseAdmin;
using Google.Apis.Auth.OAuth2;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using HsumChaint.Database.Models;
using HsumChaint.Shared.Configuration;
using System.Net;
using System.Text;
using System.Linq;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;

namespace HsumChaint.API.Extensions;

public static class DependencyInjectionExtensions
{
    private static readonly Lock FirebaseInitLock = new();

    public static IServiceCollection AddApiServices(this IServiceCollection services)
    {
        services.AddControllers();
        services.AddHttpContextAccessor();
        services.AddScoped<IAuthorizationHandler, PermissionAuthorizationHandler>();
        services.AddAuthorization(options =>
        {
            foreach (var permission in Permissions.All.Concat(SpacePermissions.All))
                options.AddPolicy(permission, policy => policy.RequireAuthenticatedUser().AddRequirements(new PermissionRequirement(permission)));
        });
        services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();

        return services;
    }

    public static WebApplicationBuilder AddFirebaseConfiguration(this WebApplicationBuilder builder)
    {
        var configCredentialPath = builder.Configuration["Firebase:CredentialPath"];
        string configuredCredentialPath = string.IsNullOrWhiteSpace(configCredentialPath)
            ? Environment.GetEnvironmentVariable("FIREBASE_CREDENTIAL_PATH") ?? string.Empty
            : configCredentialPath;

        if (string.IsNullOrWhiteSpace(configuredCredentialPath))
        {
            return builder;
        }

        var resolvedPath = ResolveCredentialPath(builder.Environment.ContentRootPath, configuredCredentialPath);

        if (!File.Exists(resolvedPath))
        {
            return builder;
        }

        if (FirebaseApp.DefaultInstance is null)
        {
            lock (FirebaseInitLock)
            {
                if (FirebaseApp.DefaultInstance is null)
                {
                    FirebaseApp.Create(new AppOptions
                    {
                        Credential = CredentialFactory
                            .FromFile<ServiceAccountCredential>(resolvedPath)
                            .ToGoogleCredential()
                    });
                }
            }
        }

        return builder;
    }

    public static IServiceCollection AddJwtAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<JwtOptions>(configuration.GetSection("JwtConfig"));

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                var jwtSection = configuration.GetSection("JwtConfig");
                var issuer = jwtSection["Issuer"] ?? string.Empty;
                var audience = jwtSection["Audience"] ?? string.Empty;
                var secret = jwtSection["Key"] ?? string.Empty;

                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidIssuer = issuer,
                    ValidAudience = audience,
                    ValidateLifetime = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret)),
                    ValidateIssuerSigningKey = true
                };
            });

        return services;
    }

    private static string ResolveCredentialPath(string contentRoot, string credentialPath)
    {
        if (string.IsNullOrWhiteSpace(credentialPath))
        {
            return credentialPath;
        }

        if (Path.IsPathRooted(credentialPath))
        {
            return credentialPath;
        }

        return Path.Combine(contentRoot, credentialPath);
    }
    public static IServiceCollection AddAppRateLimiting(this IServiceCollection services, IConfiguration? configuration = null)
    {
        var trustedProxies = configuration?.GetSection("ReverseProxy:KnownProxies").Get<string[]>()?
            .Select(proxy => IPAddress.TryParse(proxy, out var ip) ? ip : null)
            .Where(ip => ip is not null)
            .Cast<IPAddress>()
            .ToArray() ?? [];

        if (trustedProxies.Length > 0)
        {
            services.Configure<ForwardedHeadersOptions>(options =>
            {
                options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
                options.KnownIPNetworks.Clear();
                options.KnownProxies.Clear();
                foreach (var ip in trustedProxies)
                {
                    options.KnownProxies.Add(ip);
                }
            });
        }

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, cancellationToken) =>
            {
                context.HttpContext.Response.ContentType = "application/json";
                await context.HttpContext.Response.WriteAsJsonAsync(new
                {
                    IsSuccess = false,
                    Message = "Too many requests. Please try again later."
                }, cancellationToken: cancellationToken);
            };

            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
            {
                var clientIp = httpContext.Connection.RemoteIpAddress?.ToString() ?? "anonymous";

                return RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: clientIp,
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        AutoReplenishment = true,
                        PermitLimit = 60,
                        Window = TimeSpan.FromMinutes(1)
                    });
            });
        });

        return services;
    }
}
