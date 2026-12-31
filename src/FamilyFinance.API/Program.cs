using System.Text;
using FamilyFinance.API.Auth;
using FamilyFinance.API.Middleware;
using FamilyFinance.Application;
using FamilyFinance.Application.Abstractions;
using FamilyFinance.Application.Backup;
using FamilyFinance.Infrastructure;
using FamilyFinance.Infrastructure.Auth;
using FamilyFinance.Infrastructure.Import;
using FamilyFinance.Infrastructure.Persistence;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

var maxRestoreRequestBytes = BackupLimits.ResolveMaxRestoreRequestBytes(
    builder.Configuration.GetValue("Backup:MaxBackupZipBytes", 0L),
    builder.Configuration.GetValue("Backup:MultipartEnvelopeMarginBytes", 0L));
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = maxRestoreRequestBytes);
builder.Services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(options =>
{
    options.MultipartBodyLengthLimit = maxRestoreRequestBytes;
});

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();
builder.Services.AddControllers()
    .AddJsonOptions(options =>
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddOpenApi();

var jwt = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();
if (string.IsNullOrWhiteSpace(jwt.Key) || jwt.Key.Length < 32)
{
    throw new InvalidOperationException("Jwt:Key deve ter pelo menos 32 caracteres.");
}

builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateIssuerSigningKey = true,
            ValidateLifetime = true,
            ValidIssuer = jwt.Issuer,
            ValidAudience = jwt.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = options.DefaultPolicy;
});

var origins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? ["http://localhost:4200"];
builder.Services.AddCors(options =>
{
    options.AddPolicy("Client", policy =>
        policy.WithOrigins(origins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials());
});

var app = builder.Build();

app.UseMiddleware<ExceptionHandlingMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/openapi/v1.json", "Family Finance");
        options.RoutePrefix = "swagger";
    });
}
else
{
    app.UseHttpsRedirection();
    app.UseHsts();
}

app.UseCors("Client");
app.UseAuthentication();
app.UseMiddleware<WorkspaceResolutionMiddleware>();
app.UseAuthorization();
app.UseMiddleware<RestoreWriteGateMiddleware>();
app.MapControllers();

using (var scope = app.Services.CreateScope())
{
    scope.ServiceProvider.GetRequiredService<FileStorageLayout>().EnsureInitialized();
    var restoreGate = scope.ServiceProvider.GetRequiredService<IRestoreGate>();
    var preserved = scope.ServiceProvider.GetRequiredService<IEmergencyRecoveryStore>().ListPreserved();
    if (preserved.Count > 0 || restoreGate.RequiresManualRecovery)
    {
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("BackupRecovery");
        logger.LogWarning(
            "A instalação aguarda recuperação manual. Cópias preservadas: {Slots}",
            preserved.Count == 0 ? "(nenhuma listada)" : string.Join(", ", preserved.Select(slot => "emergency/" + slot)));
    }

    if (!restoreGate.RequiresManualRecovery)
    {
        var db = scope.ServiceProvider.GetRequiredService<FamilyFinanceDbContext>();
        await db.Database.MigrateAsync();
        await EnsureCatalogInstitutionsAsync(db);
        await EnsureCatalogCategoriesAsync(db);
    }
}

await app.RunAsync();

static async Task EnsureCatalogInstitutionsAsync(FamilyFinanceDbContext db)
{
    var workspaces = await db.Workspaces.IgnoreQueryFilters().Select(x => x.Id).ToListAsync();
    var existing = await db.Institutions.IgnoreQueryFilters()
        .Select(x => new { x.WorkspaceId, x.Code })
        .ToListAsync();
    var now = DateTimeOffset.UtcNow;
    foreach (var workspaceId in workspaces)
    {
        foreach (var institution in FamilyFinance.Core.Seed.PersonalInstitutionCatalog.DefaultInstitutions)
        {
            if (existing.Any(x => x.WorkspaceId == workspaceId && x.Code == institution.Code))
            {
                continue;
            }

            db.Institutions.Add(new FamilyFinance.Core.Entities.FinancialInstitution
            {
                Id = Guid.NewGuid(),
                WorkspaceId = workspaceId,
                Name = institution.Name,
                Code = institution.Code,
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
            });
        }
    }

    await db.SaveChangesAsync();
}

static async Task EnsureCatalogCategoriesAsync(FamilyFinanceDbContext db)
{
    var workspaces = await db.Workspaces.IgnoreQueryFilters().Select(x => x.Id).ToListAsync();
    foreach (var workspaceId in workspaces)
    {
        await FamilyFinance.Application.Services.CategoryCatalogSeeder.EnsureAsync(db, workspaceId, CancellationToken.None);
    }
}

public partial class Program;
