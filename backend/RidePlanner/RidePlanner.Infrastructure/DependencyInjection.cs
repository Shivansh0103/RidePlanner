using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using RidePlanner.Application.Abstractions.Copilot;
using RidePlanner.Application.Abstractions.Identity;
using RidePlanner.Application.Abstractions.Notifications;
using RidePlanner.Application.Abstractions.Persistence;
using RidePlanner.Application.Abstractions.RouteIntelligence;
using RidePlanner.Infrastructure.Copilot;
using RidePlanner.Infrastructure.Identity;
using RidePlanner.Infrastructure.Notifications;
using RidePlanner.Infrastructure.Persistence;
using RidePlanner.Infrastructure.Persistence.Repositories;
using RidePlanner.Infrastructure.RouteIntelligence;

namespace RidePlanner.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("RidePlannerDatabase");

        if (string.IsNullOrWhiteSpace(connectionString) || string.Equals(connectionString, "InMemory", StringComparison.OrdinalIgnoreCase))
        {
            services.AddDbContext<RidePlannerDbContext>(options =>
                options.UseInMemoryDatabase("RidePlannerDb"));
        }
        else
        {
            services.AddDbContext<RidePlannerDbContext>(options =>
                options.UseNpgsql(connectionString, npgsqlOptions =>
                {
                    npgsqlOptions.EnableRetryOnFailure(
                        maxRetryCount: 3,
                        maxRetryDelay: TimeSpan.FromSeconds(5),
                        errorCodesToAdd: null);
                }));
        }

        var dataProtectionBuilder = services.AddDataProtection();
        if (!string.IsNullOrWhiteSpace(connectionString) && !string.Equals(connectionString, "InMemory", StringComparison.OrdinalIgnoreCase))
        {
            dataProtectionBuilder.PersistKeysToDbContext<RidePlannerDbContext>();
        }

        services.AddMemoryCache();
        services.AddHttpContextAccessor();

        var jwtSettings = configuration.GetSection(JwtSettings.SectionName).Get<JwtSettings>() ?? new JwtSettings();
        services.Configure<JwtSettings>(configuration.GetSection(JwtSettings.SectionName));

        var authBuilder = services.AddAuthentication(options =>
        {
            options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
            options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
        })
        .AddJwtBearer(options =>
        {
            options.RequireHttpsMetadata = false;
            options.SaveToken = true;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.Secret)),
                ValidateIssuer = !string.IsNullOrWhiteSpace(jwtSettings.Issuer),
                ValidIssuer = jwtSettings.Issuer,
                ValidateAudience = !string.IsNullOrWhiteSpace(jwtSettings.Audience),
                ValidAudience = jwtSettings.Audience,
                ValidateLifetime = true,
                ClockSkew = TimeSpan.Zero
            };
        })
        .AddCookie(IdentityConstants.ExternalScheme, options =>
        {
            options.Cookie.Name = "RidePlanner.External";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            options.ExpireTimeSpan = TimeSpan.FromMinutes(10);
        });

        var googleClientId = configuration["Authentication:Google:ClientId"];
        var googleClientSecret = configuration["Authentication:Google:ClientSecret"];
        if (string.IsNullOrWhiteSpace(googleClientId) || string.IsNullOrWhiteSpace(googleClientSecret))
        {
            googleClientId = "development-placeholder-google-client-id";
            googleClientSecret = "development-placeholder-google-client-secret";
        }

        authBuilder.AddGoogle(options =>
        {
            options.ClientId = googleClientId;
            options.ClientSecret = googleClientSecret;
            options.SignInScheme = IdentityConstants.ExternalScheme;
            options.SaveTokens = false;
            options.CallbackPath = "/api/signin-google";
        });

        services.AddIdentityCore<ApplicationUser>(options =>
        {
            options.User.RequireUniqueEmail = true;

            // Lockout settings
            options.Lockout.AllowedForNewUsers = true;
            options.Lockout.MaxFailedAccessAttempts = 5;
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        })
        .AddRoles<IdentityRole<Guid>>()
        .AddEntityFrameworkStores<RidePlannerDbContext>()
        .AddSignInManager()
        .AddDefaultTokenProviders();

        var resetTokenHours = configuration.GetValue<double>("Identity:PasswordResetTokenLifespanHours", 2);
        services.Configure<DataProtectionTokenProviderOptions>(options =>
        {
            options.TokenLifespan = TimeSpan.FromHours(resetTokenHours);
        });

        services.AddScoped<IUnitOfWork, UnitOfWork>();

        services.AddScoped<ITripRepository, TripRepository>();
        services.AddScoped<ICopilotTripPersistence, CopilotTripPersistence>();
        services.AddScoped<ITripStopRepository, TripStopRepository>();
        services.AddScoped<IChecklistRepository, ChecklistRepository>();
        services.AddScoped<IAccommodationRepository, AccommodationRepository>();
        services.AddScoped<IExpenseRepository, ExpenseRepository>();
        services.AddScoped<ITripDocumentRepository, TripDocumentRepository>();
        services.AddScoped<IEmergencyContactRepository, EmergencyContactRepository>();
        services.AddScoped<ITripMemoryRepository, TripMemoryRepository>();
        services.AddScoped<IUserProfileRepository, UserProfileRepository>();
        services.AddScoped<IJwtTokenGenerator, JwtTokenGenerator>();
        services.AddScoped<IRefreshTokenService, RefreshTokenService>();
        services.AddScoped<IIdentityService, IdentityService>();
        services.AddScoped<ICurrentUserService, CurrentUserService>();

        services.Configure<EmailSettings>(configuration.GetSection(EmailSettings.SectionName));
        var emailSettings = configuration.GetSection(EmailSettings.SectionName).Get<EmailSettings>() ?? new EmailSettings();

        services.Configure<CopilotSettings>(configuration.GetSection(CopilotSettings.SectionName));
        services.AddSingleton<GeminiModelCooldownTracker>();
        services.AddHttpClient<IExpeditionDraftGenerator, GeminiExpeditionDraftGenerator>();
        services.AddHttpClient<IExpeditionPlanAdvisor, GeminiExpeditionDraftGenerator>();

        services.Configure<GoogleMapsServerSettings>(configuration.GetSection(GoogleMapsServerSettings.SectionName));
        services.AddHttpClient<IPlaceResolutionService, GooglePlacesResolutionService>();
        services.AddHttpClient<IRouteDistanceService, GoogleRoutesDistanceService>();

        services.AddSingleton(TimeProvider.System);
        services.Configure<RouteIntelligenceSettings>(configuration.GetSection(RouteIntelligenceSettings.SectionName));
        services.AddHttpClient<IWeatherService, OpenMeteoWeatherService>();
        services.AddHttpClient<IElevationService, OpenMeteoElevationService>();
        services.AddSingleton<PlacePhotoCache>();
        services.AddHttpClient<IPlacePhotoService, GooglePlacePhotoService>();

        services.AddSingleton<ISmtpClientFactory, DefaultSmtpClientFactory>();

        if (string.Equals(emailSettings.Provider, "Resend", StringComparison.OrdinalIgnoreCase))
        {
            services.AddHttpClient<IEmailSender, ResendEmailSender>();
        }
        else if (string.Equals(emailSettings.Provider, "Smtp", StringComparison.OrdinalIgnoreCase))
        {
            services.AddTransient<IEmailSender, SmtpEmailSender>();
        }
        else if (string.IsNullOrWhiteSpace(emailSettings.Provider) || string.Equals(emailSettings.Provider, "Development", StringComparison.OrdinalIgnoreCase))
        {
            services.AddTransient<IEmailSender, DevelopmentEmailSender>();
        }
        else
        {
            throw new InvalidOperationException(
                $"Invalid email provider '{emailSettings.Provider}'. Supported providers are 'Development', 'Resend', and 'Smtp'.");
        }

        return services;
    }
}