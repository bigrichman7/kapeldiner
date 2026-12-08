using KapeldinerService.Infrastructure.Postgres;
using KapeldinerService.Infrastructure.Postgres.Authentication;
using KapeldinerService.Web.Auth;
using KapeldinerService.Web.Events;
using KapeldinerService.Web.Tickets;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Infrastructure;
using Scalar.AspNetCore;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

QuestPDF.Settings.License = LicenseType.Community;

var connectionString = builder.Configuration.GetConnectionString("KapeldinerServiceDb");

builder.Services.AddDbContextFactory<KapeldinerServiceDbContext>(options => options.UseNpgsql(connectionString));

builder.Services.AddSingleton<IPasswordHasher<AuthUser>, PasswordHasher<AuthUser>>();
builder.Services.AddSingleton<IUserEmailSender, SmtpUserEmailSender>();
builder.Services.AddSingleton<IEventTicketPdfGenerator, EventTicketPdfGenerator>();
builder.Services.AddSingleton<EfAuthenticationTicketStore>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<EventCompletionService>();
builder.Services.AddHostedService<EventCompletionBackgroundService>();
builder.Services.AddHostedService<AdminBootstrapper>();

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders =
        ForwardedHeaders.XForwardedFor
        | ForwardedHeaders.XForwardedHost
        | ForwardedHeaders.XForwardedProto;
    options.ForwardLimit = 2;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

bool isProduction = builder.Environment.IsProduction();
string? publicBaseUrl = builder.Configuration["PublicBaseUrl"];
if (isProduction
    && (!Uri.TryCreate(publicBaseUrl, UriKind.Absolute, out Uri? publicBaseUri)
        || !string.Equals(publicBaseUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
        || string.IsNullOrWhiteSpace(publicBaseUri.Host)
        || !string.Equals(publicBaseUri.AbsolutePath, "/", StringComparison.Ordinal)
        || !string.IsNullOrEmpty(publicBaseUri.Query)
        || !string.IsNullOrEmpty(publicBaseUri.Fragment)
        || !string.IsNullOrEmpty(publicBaseUri.UserInfo)))
{
    throw new InvalidOperationException("Production requires PublicBaseUrl to be an HTTPS origin without a URL path.");
}

string authCookieName = isProduction ? "__Host-Kapeldiner.Session" : "Kapeldiner.Session";
CookieSecurePolicy securePolicy = isProduction ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = authCookieName;
        options.Cookie.HttpOnly = true;
        options.Cookie.IsEssential = true;
        options.Cookie.Path = "/";
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = securePolicy;
        options.ExpireTimeSpan = TimeSpan.FromHours(24);
        options.SlidingExpiration = true;
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    });
builder.Services.AddOptions<CookieAuthenticationOptions>(CookieAuthenticationDefaults.AuthenticationScheme)
    .Configure<EfAuthenticationTicketStore>((options, ticketStore) => options.SessionStore = ticketStore);

builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-TOKEN";
    options.Cookie.Name = isProduction ? "__Host-Kapeldiner.AntiForgery" : "Kapeldiner.AntiForgery";
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.Path = "/";
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = securePolicy;
});

builder.Services.AddAuthorization(options =>
    options.AddPolicy("AdministratorOnly", policy => policy.RequireRole(AuthRoles.Administrator)));
builder.Services.AddSingleton<IAuthorizationMiddlewareResultHandler, ApiAuthorizationResultHandler>();

// Нативный OpenAPI .NET 9/10
builder.Services.AddOpenApi();

// Для тестового контроллера
builder.Services.AddControllers();

builder.Services.AddHealthChecks();

WebApplication app = builder.Build();

app.UseForwardedHeaders();
app.UseRouting();
app.UseAuthentication();
app.UseMiddleware<CsrfValidationMiddleware>();
app.UseAuthorization();

// Minimal API endpoints
app.MapGet("/", () => "Капельдинер: сервис работает!");
app.MapGet("/robots.txt", () => Results.Text("User-agent: *\nDisallow: /\n", "text/plain"));

app.MapHealthChecks("/api/health");

// MVC контроллеры
app.MapControllers();

if (!app.Environment.IsProduction())
{
    app.MapOpenApi();              // /openapi/v1.json
    app.MapScalarApiReference();   // /scalar/v1
}

await app.RunAsync();

public partial class Program
{
    protected Program()
    {
    }
}