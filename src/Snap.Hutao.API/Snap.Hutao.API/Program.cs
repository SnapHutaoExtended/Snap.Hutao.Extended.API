// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using Quartz;
using Quartz.AspNetCore;
using Quartz.Simpl;
using Snap.Hutao.API.Controller.Filter;
using Snap.Hutao.API.Core;
using Snap.Hutao.API.Model.Context;
using Snap.Hutao.API.Model.Entity.Passport;
using Snap.Hutao.API.Model.Response;
using Snap.Hutao.API.Option;
using Snap.Hutao.API.Service.Yae;
using System.Net;
using System.Threading.RateLimiting;

namespace Snap.Hutao.API;

public static class Program
{
    public static void Main(string[] args)
    {
        DotEnvConfiguration.Load();
        WebApplicationBuilder appBuilder = WebApplication.CreateBuilder(args);

        IServiceCollection services = appBuilder.Services;

        AppOptions appOptions = appBuilder.Configuration.GetSection("App").Get<AppOptions>() ?? new();
        string assetUrl = $"{appOptions.PublicBaseUrl.TrimEnd('/')}/_assets";
        appOptions.StaticRawBaseUrl ??= $"{assetUrl}/raw";
        appOptions.StaticZipBaseUrl ??= $"{assetUrl}/zip";
        appOptions.StaticClientBaseUrl ??= $"{assetUrl}/client";
        appOptions.StaticMetadataBaseUrl ??= $"{assetUrl}/metadata";
        appOptions.StaticLowRawBaseUrl ??= appOptions.StaticRawBaseUrl;
        appOptions.StaticLowZipBaseUrl ??= appOptions.StaticZipBaseUrl;

        // Services
        services
            .AddAuthorization()
            .AddCors(options => options.AddDefaultPolicy(builder => builder.AllowAnyMethod().AllowAnyHeader().AllowAnyOrigin()))
            .AddDbContextPool<AppDbContext>(options =>
            {
                string connectionString = appBuilder.Configuration.GetConnectionString("ApiMysql8")
                    ?? throw new InvalidOperationException("ConnectionStrings__ApiMysql8 is required for database endpoints.");

                options
                    .UseMySql(connectionString, ServerVersion.AutoDetect(connectionString))
                    .ConfigureWarnings(c => c.Log((RelationalEventId.CommandExecuted, LogLevel.Debug)));
            })
            .AddEndpointsApiExplorer()
            .AddHttpClient()
            .AddMemoryCache()
            .AddRateLimiter(options =>
            {
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                options.AddPolicy("metadata-git", context => RateLimitPartition.GetConcurrencyLimiter(
                    "metadata-git", _ => new ConcurrencyLimiterOptions { PermitLimit = 8 }));
            })
            .AddProblemDetails(options =>
            {
                options.CustomizeProblemDetails = context =>
                {
                    context.ProblemDetails.Extensions["retcode"] = context.ProblemDetails.Status ?? (int)ReturnCode.InternalStateException;
                    context.ProblemDetails.Extensions["message"] = context.ProblemDetails.Title ?? string.Empty;
                };
            })
            .AddQuartz(config =>
            {
                config.UseJobFactory<MicrosoftDependencyInjectionJobFactory>();
            })
            .AddQuartzServer(options => options.WaitForJobsToComplete = true)
            .AddResponseCompression()

            // .AddSingleton<DiscordService>()
            .AddSingleton(appOptions)
            .AddSingleton<YaeMetadataService>()
            .AddTransient<ValidateMaintainPermission>();

        // Authentication
        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(JwtBearerDefaults.AuthenticationScheme, options =>
            {
                options.TokenValidationParameters = new()
                {
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = appOptions.GetJwtSecurityKey(),
                    ValidateIssuer = true,
                    ValidIssuer = appOptions.JwtIssuer,
                    ValidateAudience = false,
                    RequireExpirationTime = true,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromSeconds(10),
                };
            });

        // Identity
        services
            .AddIdentityCore<HutaoUser>(options =>
            {
                PasswordOptions passwordOptions = options.Password;

                passwordOptions.RequiredLength = 8;
                passwordOptions.RequiredUniqueChars = 0;
                passwordOptions.RequireLowercase = false;
                passwordOptions.RequireUppercase = false;
                passwordOptions.RequireNonAlphanumeric = false;
                passwordOptions.RequireDigit = false;
            })
            .AddEntityFrameworkStores<AppDbContext>();

        // Mvc
        services
            .AddControllers(options =>
            {
                // Disable non-nullable as [Required]
                options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
            })
            .AddJsonOptions(options =>
            {
                JsonSerializerOptions jsonOptions = options.JsonSerializerOptions;

                jsonOptions.PropertyNamingPolicy = null;
                jsonOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
                jsonOptions.Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping;
                jsonOptions.PropertyNameCaseInsensitive = true;
                jsonOptions.WriteIndented = true;
            });

        WebApplication app = appBuilder.Build();

        // 中间件的顺序敏感
        // https://learn.microsoft.com/zh-cn/aspnet/core/fundamentals/middleware/#middleware-order
        // ExceptionHandler
        app.UseExceptionHandler();

        ForwardedHeadersOptions forwardedHeaders = new()
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
            ForwardLimit = 1,
        };
        if (!string.IsNullOrWhiteSpace(appOptions.ForwardedProxyAddress))
        {
            IPAddress trustedProxy = IPAddress.Parse(appOptions.ForwardedProxyAddress);
            forwardedHeaders.KnownProxies.Add(trustedProxy);
            forwardedHeaders.KnownProxies.Add(trustedProxy.MapToIPv6());
        }

        app.UseForwardedHeaders(forwardedHeaders);
        app.UseRouting();
        app.UseRateLimiter();

        // Static Files
        app.UseDefaultFiles(new DefaultFilesOptions()
        {
            DefaultFileNames =
            {
                "index.html",
            },
        });
        app.UseStaticFiles();

        if (!string.IsNullOrWhiteSpace(appOptions.AssetPath))
        {
            FileExtensionContentTypeProvider types = new();
            types.Mappings[".appinstaller"] = "application/appinstaller";
            types.Mappings[".appx"] = "application/vns.ms-appx";
            types.Mappings[".msix"] = "application/msix";
            types.Mappings[".msixbundle"] = "application/msixbundle";
            types.Mappings[".hutaobin"] = "application/octet-stream";
            types.Mappings[".zip"] = "application/zip";

            app.UseStaticFiles(new StaticFileOptions
            {
                FileProvider = new PhysicalFileProvider(Path.GetFullPath(appOptions.AssetPath)),
                RequestPath = "/_assets",
                ContentTypeProvider = types,
                OnPrepareResponse = context =>
                {
                    if (context.File.Name.EndsWith(".appinstaller", StringComparison.OrdinalIgnoreCase))
                    {
                        context.Context.Response.Headers.CacheControl = "no-cache";
                    }
                },
            });
        }

        // Routes
        // CORS
        app.UseCors();

        // Authentication
        app.UseAuthentication();

        // Authorization
        app.UseAuthorization();

        // Custom
        app.UseResponseCompression();

        // Endpoint
        app.MapControllers();
        app.MapGet("/healthz/api", () => Results.Ok(new { status = "ok" }));

        app.Run();
    }
}
