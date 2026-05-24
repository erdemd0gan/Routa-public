using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models; 
using Routa.Data;
using Routa.Infrastructure.BackgroundServices;
using Routa.Infrastructure.GooglePlaces;
using Routa.Infrastructure.OpenAi;
using Routa.Models;
using Routa.Services;
using System.Text;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddHttpClient();
builder.Services.AddControllers().AddJsonOptions(o =>
{
    o.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    o.JsonSerializerOptions.DictionaryKeyPolicy = JsonNamingPolicy.CamelCase;
    o.JsonSerializerOptions.PropertyNameCaseInsensitive = true;
});
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials()
              .SetIsOriginAllowed(_ => true));
});
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));
builder.Services
    .AddIdentityCore<ApplicationUser>(options =>
    {
        options.Password.RequireNonAlphanumeric = false;
        options.Password.RequireUppercase = false;
        options.Password.RequireLowercase = true;
        options.Password.RequireDigit = false;
        options.Password.RequiredLength = 6;
    })
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders()
    .AddSignInManager();

// Password Service - Şifre hashleme ve doğrulama için ayrı servis
builder.Services.AddScoped<IPasswordHasher<ApplicationUser>, PasswordService<ApplicationUser>>();

// JWT Service
builder.Services.Configure<JwtSettings>(builder.Configuration.GetSection("Jwt"));
builder.Services.AddScoped<IJwtService, JwtService>();
builder.Services.Configure<SmtpEmailSenderOptions>(builder.Configuration.GetSection("Smtp"));
builder.Services.AddScoped<IEmailSenderService, SmtpEmailSenderService>();

// Google Maps / Places API ayarları (Options Pattern)
builder.Services.Configure<GoogleMapsOptions>(builder.Configuration.GetSection("GoogleMaps"));

// Redis Cache (StackExchangeRedisCache) - IDistributedCache implementasyonu
// appsettings.json içindeki "ConnectionStrings:RedisConnection" değeri kullanılarak yapılandırılır.
builder.Services.AddStackExchangeRedisCache(options =>
{
    options.Configuration = builder.Configuration.GetConnectionString("RedisConnection");
    options.InstanceName = "Routa_";
});

// Google Places servisi - HttpClient + Redis cache ile
builder.Services.AddHttpClient<IGooglePlacesService, GooglePlacesService>(client =>
{
    client.BaseAddress = new Uri("https://places.googleapis.com/v1/");
});

// Route (rota) servisi
builder.Services.AddScoped<IRouteService, RouteService>();

builder.Services.AddScoped<IPlaceRecommendationService, PlaceRecommendationService>();

// Place keşif servisi (Google + DB + GPT)
builder.Services.AddScoped<IPlaceService, PlaceService>();

builder.Services.AddHttpClient<IOpenAiPublicRouteComposerService, OpenAiPublicRouteComposerService>(client =>
{
    client.BaseAddress = new Uri("https://api.openai.com");
});
builder.Services.AddScoped<ISuggestedRouteService, SuggestedRouteService>();

// Favori servisi
builder.Services.AddScoped<IFavoriteService, FavoriteService>();

// Analiz servisi
builder.Services.AddScoped<IAnalyticsService, AnalyticsService>();

// Rapor servisi
builder.Services.AddScoped<IReportService, ReportService>();

// Background servis: Gece yarısı eski aktif rotaları temizler
builder.Services.AddHostedService<RouteCleanupService>();

// OpenAI Place Tagger servisi
builder.Services.Configure<OpenAiOptions>(builder.Configuration.GetSection("OpenAI"));
builder.Services.AddHttpClient<IOpenAiPlaceTaggerService, OpenAiPlaceTaggerService>(client =>
{
    client.BaseAddress = new Uri("https://api.openai.com");
});

var jwtSettings = builder.Configuration.GetSection("Jwt").Get<JwtSettings>() ?? new JwtSettings();
var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.Secret ?? "dev_secret_change"));

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = jwtSettings.Issuer,
        ValidAudience = jwtSettings.Audience,
        IssuerSigningKey = key
    };
});
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Routa API",
        Version = "v1"
    });
    var securityScheme = new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Description = "JWT Bearer token giriniz. ",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Reference = new OpenApiReference
        {
            Type = ReferenceType.SecurityScheme,
            Id = JwtBearerDefaults.AuthenticationScheme
        }
    };

    c.AddSecurityDefinition(JwtBearerDefaults.AuthenticationScheme, securityScheme);
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        { securityScheme, Array.Empty<string>() }
    });
});

var app = builder.Build();

// Veritabanı tablolarını otomatik migrate et
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    db.Database.Migrate();
}

if (!string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString("RedisConnection")))
{
    try
    {
        using var scope = app.Services.CreateScope();
        var cache = scope.ServiceProvider.GetRequiredService<IDistributedCache>();
        var probeKey = "cache_probe_" + Guid.NewGuid().ToString("N");
        await cache.SetStringAsync(
            probeKey,
            "ok",
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(1) });
        var v = await cache.GetStringAsync(probeKey);
        await cache.RemoveAsync(probeKey);
        if (v != "ok")
            throw new InvalidOperationException("Redis okunanı yazılan değerle eşleşmedi.");
        app.Logger.LogInformation("Redis önbellek: smoke test başarılı.");
    }
    catch (Exception ex)
    {
        app.Logger.LogWarning(ex, "Redis önbellek smoke testi başarısız; InstanceName veya bağlantı dizesini kontrol edin.");
    }
}
else
{
    app.Logger.LogWarning("RedisConnection yapılandırılmadı; IDistributedCache çalışma anında hata verebilir.");
}

// HTTP pipeline
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "Routa API v1");
        c.DisplayRequestDuration();
    });
}

app.UseHttpsRedirection();

app.UseCors();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();
