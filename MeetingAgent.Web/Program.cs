using MeetingAgent.Application;
using MeetingAgent.Application.Abstractions;
using MeetingAgent.Application.Common.Options;
using MeetingAgent.Infrastructure;
using MeetingAgent.Infrastructure.Persistence;
using MeetingAgent.Web.Filters;
using MeetingAgent.Web.Infrastructure;
using MeetingAgent.Web.Middleware;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

// Sem honrar X-Forwarded-Proto atrás do TLS do Azure, UseHttpsRedirection entra em loop.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

builder.Services.AddControllersWithViews(options => options.Filters.Add<ForcePasswordChangeFilter>());
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();

builder.Services.AddApplication(builder.Configuration);
builder.Services.AddInfrastructure(
    builder.Configuration,
    allowUnsignedWebhooks: builder.Environment.IsDevelopment());

builder.Services.AddOptions<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme)
    .Configure<IOptions<UserAdminOptions>>((options, userAdminOptions) =>
    {
        options.LoginPath = "/Account/Login";
        options.LogoutPath = "/Account/Logout";
        options.AccessDeniedPath = "/Account/AccessDenied";
        options.ExpireTimeSpan = TimeSpan.FromMinutes(userAdminOptions.Value.SessionTimeoutMinutes);
        options.SlidingExpiration = true;
    });

var app = builder.Build();

app.UseForwardedHeaders();

app.UseMiddleware<ExceptionHandlingMiddleware>();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

await DatabaseMigrator.MigrateAsync(app.Services);
await DatabaseSeeder.SeedAsync(app.Services);

app.Run();
