using EsportsTraining.Infrastructure;
using EsportsTraining.Api.Accounts;
using EsportsTraining.Api.Controllers;
using EsportsTraining.Application.EyeCare;
using EsportsTraining.Application.Accounts;
using EsportsTraining.Application.Training;
using EsportsTraining.Infrastructure.Database;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;

var builder = WebApplication.CreateBuilder(args);
var enableEyeCareRestPreview = builder.Configuration.GetValue<bool>("EyeCareTesting:Enabled");
if (enableEyeCareRestPreview && !builder.Environment.IsDevelopment())
{
    throw new InvalidOperationException("The eye-care rest preview endpoint is only available in Development.");
}
if (enableEyeCareRestPreview && builder.Configuration["EyeCareTesting:ApiBindAddress"] != "127.0.0.1")
{
    throw new InvalidOperationException("The eye-care rest preview endpoint requires API_BIND_ADDRESS=127.0.0.1.");
}

builder.Logging.ClearProviders();
builder.Logging.AddConsole();

// Add services to the container.

builder.Services.AddControllers();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<CurrentAccount>();
builder.Services.AddScoped<TrainingSessionService>();
builder.Services.AddInfrastructure(builder.Configuration);

var authority = builder.Configuration["Authentication:Authority"];
var audience = builder.Configuration["Authentication:Audience"];
if (string.IsNullOrWhiteSpace(authority) || string.IsNullOrWhiteSpace(audience))
{
    throw new InvalidOperationException(
        "Authentication:Authority and Authentication:Audience must be configured for the external OIDC provider.");
}
if (!Uri.TryCreate(authority, UriKind.Absolute, out var authorityUri))
{
    throw new InvalidOperationException("Authentication:Authority must be an absolute URL.");
}

var allowDevelopmentHttpAuthority = builder.Environment.IsDevelopment() &&
                                    authorityUri.Scheme == Uri.UriSchemeHttp;
if (authorityUri.Scheme != Uri.UriSchemeHttps && !allowDevelopmentHttpAuthority)
{
    throw new InvalidOperationException(
        "Authentication:Authority must use HTTPS outside the local Development environment.");
}

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.Authority = authority;
        options.Audience = audience;
        var metadataAddress = builder.Configuration["Authentication:MetadataAddress"];
        if (!string.IsNullOrWhiteSpace(metadataAddress)) options.MetadataAddress = metadataAddress;
        options.TokenValidationParameters.ValidIssuer = authority;
        options.RequireHttpsMetadata = !allowDevelopmentHttpAuthority;
        options.MapInboundClaims = false;
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                if (string.IsNullOrWhiteSpace(context.Principal?.FindFirst("sub")?.Value) ||
                    string.IsNullOrWhiteSpace(context.Principal?.FindFirst("iss")?.Value) ||
                    context.Principal.FindFirst("sub")!.Value.Contains('\0') ||
                    context.Principal.FindFirst("iss")!.Value.Contains('\0'))
                {
                    context.Fail("The access token must contain valid issuer and subject claims.");
                    return;
                }

                await context.HttpContext.RequestServices.GetRequiredService<CurrentAccount>()
                    .ResolveAsync(context.Principal!, context.HttpContext.RequestAborted);
            }
        };
    });
builder.Services.AddAuthorization();

var app = builder.Build();

// Reject missing or invalid catalogs before database migrations or accepting requests.
_ = app.Services.GetRequiredService<ITrainingConfigurationCatalog>();

await using (var scope = app.Services.CreateAsyncScope())
{
    var databaseInitializer = scope.ServiceProvider.GetRequiredService<DatabaseInitializer>();
    await databaseInitializer.InitializeAsync(app.Lifetime.ApplicationStopping);
}

app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
if (enableEyeCareRestPreview)
{
    app.MapPost("/api/v1/dev/eye-care/rest-preview", async (
        CurrentAccount currentAccount,
        EyeCareService eyeCare,
        CancellationToken cancellationToken) =>
    {
        var account = await currentAccount.GetAsync(cancellationToken);
        var state = await eyeCare.StartDeveloperRestPreviewAsync(account.AccountId, cancellationToken);
        return Results.Ok(new EyeCareResponse(
            state.IntervalMinutes,
            state.AccumulatedTrainingMilliseconds,
            state.RestUntilUtc,
            state.TrainingEligibleAfterUtc,
            state.ServerTimeUtc,
            state.IsRestRequired));
    }).RequireAuthorization();
    app.MapPost("/api/v1/dev/eye-care/rest-preview/shorten", async (
        CurrentAccount currentAccount,
        EyeCareService eyeCare,
        CancellationToken cancellationToken) =>
    {
        var account = await currentAccount.GetAsync(cancellationToken);
        var state = await eyeCare.ShortenDeveloperRestAsync(account.AccountId, cancellationToken);
        return Results.Ok(new EyeCareResponse(
            state.IntervalMinutes,
            state.AccumulatedTrainingMilliseconds,
            state.RestUntilUtc,
            state.TrainingEligibleAfterUtc,
            state.ServerTimeUtc,
            state.IsRestRequired));
    }).RequireAuthorization();
}

app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false
});
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = registration => registration.Tags.Contains("ready")
});

app.Run();

public partial class Program { }
