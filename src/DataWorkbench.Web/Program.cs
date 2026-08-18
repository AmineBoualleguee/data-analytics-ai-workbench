using DataWorkbench.Infrastructure;
using DataWorkbench.Web.Components;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// Structured logging via Serilog, configured from appsettings. A credential
// destructuring policy is added alongside the database connectors so passwords never
// reach a sink.
builder.Services.AddSerilog((services, loggerConfiguration) => loggerConfiguration
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext()
    // Never let a user database password reach a sink, structured or not.
    .Destructure.With(new DataWorkbench.Infrastructure.Logging.CredentialsDestructuringPolicy()));

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Infrastructure owns the Postgres pools and registers the "postgres" readiness check.
builder.Services.AddInfrastructure(builder.Configuration);

// Dashboard pins are per-session (per Blazor circuit).
builder.Services.AddScoped<DataWorkbench.Web.State.DashboardState>();

var app = builder.Build();

app.UseSerilogRequestLogging();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

// Liveness: process is running and the pipeline responds. No dependency checks, so
// a slow database never restarts a healthy container.
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });

// Readiness: only checks tagged "ready" (Postgres now; Ollama in a later phase).
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready"),
});

app.Run();

// Exposed so WebApplicationFactory-based integration tests can boot this host.
public partial class Program;
