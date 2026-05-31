using StudentPortal.Diagnostics.Middleware;
using StudentPortal.Diagnostics.Services;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text;

try
{
    StartupLog("Create WebApplication builder");
    var builder = WebApplication.CreateBuilder(args);

    StartupLog("Configure console logging");
    builder.Logging.ClearProviders();
    builder.Logging.AddConsole();

    StartupLog("Register StudentPortal services");
    builder.Services.AddStudentPortalServices();

    var serviceSnapshot = builder.Services
        .Select(descriptor => new ServiceInfo(
            FormatType(descriptor.ServiceType),
            descriptor.Lifetime.ToString(),
            FormatImplementation(descriptor)))
        .ToArray();

    StartupLog("Build application");
    var app = builder.Build();

    StartupLog("UseMiddleware<ErrorHandlingMiddleware>");
    app.UseMiddleware<ErrorHandlingMiddleware>();

    StartupLog("Use inline request timer middleware");
    app.Use(async (context, next) =>
    {
        var startedAt = DateTimeOffset.Now;
        var stopwatch = Stopwatch.StartNew();

        context.Items["StartedAt"] = startedAt;
        context.Response.OnStarting(() =>
        {
            context.Response.Headers["X-Request-Started-At"] = startedAt.ToString("O", CultureInfo.InvariantCulture);
            context.Response.Headers["X-Processing-Time-Ms"] = stopwatch.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture);
            return Task.CompletedTask;
        });

        Console.WriteLine($"[Pipeline] --> {context.Request.Method} {context.Request.Path}{context.Request.QueryString}");
        await next();
        stopwatch.Stop();
        Console.WriteLine($"[Pipeline] <-- {context.Response.StatusCode} in {stopwatch.ElapsedMilliseconds} ms");
    });

    StartupLog("UseWhen trace=true branch");
    app.UseWhen(
        context => string.Equals(context.Request.Query["trace"], "true", StringComparison.OrdinalIgnoreCase),
        traceBranch =>
        {
            StartupLog("  UseWhen: add trace middleware");
            traceBranch.Use(async (context, next) =>
            {
                var logger = context.RequestServices
                    .GetRequiredService<ILoggerFactory>()
                    .CreateLogger("TraceBranch");

                logger.LogInformation("Trace branch handled {Method} {Path}{QueryString}",
                    context.Request.Method,
                    context.Request.Path,
                    context.Request.QueryString);

                context.Response.Headers["X-Debug-Trace"] = "true";
                await next();
            });
        });

    StartupLog("MapWhen format=plain branch");
    app.MapWhen(
        context => context.Request.Query.ContainsKey("format")
            && string.Equals(context.Request.Query["format"], "plain", StringComparison.OrdinalIgnoreCase),
        plainBranch =>
        {
            StartupLog("  MapWhen: add terminal plain-text handler");
            plainBranch.Run(async context =>
            {
                context.Response.ContentType = "text/plain; charset=utf-8";
                await context.Response.WriteAsync(
                    $"StudentPortal.Diagnostics plain response{Environment.NewLine}" +
                    $"Path: {context.Request.Path}{Environment.NewLine}" +
                    $"Query: {context.Request.QueryString}");
            });
        });

    StartupLog("Map /tools branch");
    app.Map("/tools", toolsBranch =>
    {
        StartupLog("  Map /tools/time");
        toolsBranch.Map("/time", timeBranch =>
        {
            timeBranch.Run(async context =>
            {
                var dateTimeService = context.RequestServices.GetRequiredService<IDateTimeService>();
                await context.Response.WriteAsJsonAsync(new
                {
                    route = "/tools/time",
                    time = dateTimeService.GetTime()
                });
            });
        });

        StartupLog("  Map /tools/date");
        toolsBranch.Map("/date", dateBranch =>
        {
            dateBranch.Run(async context =>
            {
                var dateTimeService = context.RequestServices.GetRequiredService<IDateTimeService>();
                await context.Response.WriteAsJsonAsync(new
                {
                    route = "/tools/date",
                    date = dateTimeService.GetDate()
                });
            });
        });

        StartupLog("  Map /tools/info");
        toolsBranch.Map("/info", infoBranch =>
        {
            infoBranch.Run(async context =>
            {
                var environmentReportService = context.RequestServices.GetRequiredService<IEnvironmentReportService>();
                await context.Response.WriteAsJsonAsync(new
                {
                    route = "/tools/info",
                    application = "StudentPortal.Diagnostics",
                    startedAt = context.Items.TryGetValue("StartedAt", out var startedAt)
                        ? startedAt
                        : null,
                    environment = environmentReportService.GetEnvironmentReport()
                });
            });
        });
    });

    StartupLog("Map /secure branch");
    app.Map("/secure", secureBranch =>
    {
        StartupLog("  UseAccessToken");
        secureBranch.UseAccessToken("portal-secure-key");

        StartupLog("  Map /secure/report");
        secureBranch.Map("/report", reportBranch =>
        {
            reportBranch.Run(async context =>
            {
                await context.Response.WriteAsJsonAsync(new
                {
                    route = "/secure/report",
                    message = "Access granted to protected diagnostics report.",
                    generatedAt = DateTimeOffset.Now
                });
            });
        });

        StartupLog("  Map /secure/admin/report");
        secureBranch.Map("/admin", adminBranch =>
        {
            adminBranch.Map("/report", reportBranch =>
            {
                reportBranch.Run(async context =>
                {
                    await context.Response.WriteAsJsonAsync(new
                    {
                        route = "/secure/admin/report",
                        message = "Access granted to protected admin diagnostics report.",
                        generatedAt = DateTimeOffset.Now
                    });
                });
            });
        });
    });

    StartupLog("MapGet /");
    app.MapGet("/", () => Results.Content(GetHomePage(), "text/html; charset=utf-8"));

    StartupLog("MapGet /env");
    app.MapGet("/env", (IWebHostEnvironment environment, IEnvironmentReportService reportService) =>
    {
        var payload = new
        {
            environment.EnvironmentName,
            environment.ApplicationName,
            environment.ContentRootPath,
            WebRootPath = environment.WebRootPath ?? "(not configured)",
            IsDevelopment = environment.IsDevelopment(),
            Report = reportService.GetEnvironmentReport()
        };

        return Results.Json(payload);
    });

    StartupLog("MapGet /di/services");
    app.MapGet("/di/services", () =>
    {
        var rows = serviceSnapshot
            .Take(25)
            .Select(service => $"""
                <tr>
                    <td>{WebUtility.HtmlEncode(service.ServiceType)}</td>
                    <td>{WebUtility.HtmlEncode(service.Lifetime)}</td>
                    <td>{WebUtility.HtmlEncode(service.ImplementationType)}</td>
                </tr>
                """);

        var html = $$"""
            <!doctype html>
            <html lang="ru">
            <head>
                <meta charset="utf-8">
                <title>DI Services</title>
                <style>
                    body { font-family: Segoe UI, Arial, sans-serif; margin: 32px; color: #1f2937; }
                    table { border-collapse: collapse; width: 100%; }
                    th, td { border: 1px solid #d1d5db; padding: 8px 10px; text-align: left; vertical-align: top; }
                    th { background: #f3f4f6; }
                    code { background: #eef2ff; padding: 2px 5px; border-radius: 4px; }
                </style>
            </head>
            <body>
                <h1>Registered Services</h1>
                <p>Total services: <code>{{serviceSnapshot.Length}}</code></p>
                <table>
                    <thead>
                        <tr>
                            <th>ServiceType</th>
                            <th>Lifetime</th>
                            <th>ImplementationType</th>
                        </tr>
                    </thead>
                    <tbody>
                        {{string.Join(Environment.NewLine, rows)}}
                    </tbody>
                </table>
            </body>
            </html>
            """;

        return Results.Content(html, "text/html; charset=utf-8");
    });

    StartupLog("Run application");
    app.Run();
}
catch (Exception exception)
{
    Console.Error.WriteLine("[Startup:FAILED]");
    Console.Error.WriteLine(exception);
    throw;
}

static void StartupLog(string message)
{
    Console.WriteLine($"[Startup] {DateTimeOffset.Now:HH:mm:ss.fff} {message}");
}

static string FormatType(Type type)
{
    if (!type.IsGenericType)
    {
        return type.FullName ?? type.Name;
    }

    var name = type.FullName ?? type.Name;
    var tickIndex = name.IndexOf('`', StringComparison.Ordinal);
    if (tickIndex >= 0)
    {
        name = name[..tickIndex];
    }

    return $"{name}<{string.Join(", ", type.GetGenericArguments().Select(FormatType))}>";
}

static string FormatImplementation(ServiceDescriptor descriptor)
{
    if (descriptor.ImplementationType is not null)
    {
        return FormatType(descriptor.ImplementationType);
    }

    if (descriptor.ImplementationInstance is not null)
    {
        return $"Instance: {FormatType(descriptor.ImplementationInstance.GetType())}";
    }

    return descriptor.ImplementationFactory is not null ? "Factory" : "(not specified)";
}

static string GetHomePage()
{
    return """
        <!doctype html>
        <html lang="ru">
        <head>
            <meta charset="utf-8">
            <title>StudentPortal.Diagnostics</title>
            <style>
                body { font-family: Segoe UI, Arial, sans-serif; margin: 32px; line-height: 1.5; color: #1f2937; }
                main { max-width: 880px; }
                a { color: #0f766e; }
                li { margin: 6px 0; }
                code { background: #eef2ff; padding: 2px 5px; border-radius: 4px; }
            </style>
        </head>
        <body>
            <main>
                <h1>StudentPortal.Diagnostics</h1>
                <p>Учебный диагностический веб-сервис для демонстрации ASP.NET Core middleware, ветвления pipeline, окружения и DI.</p>
                <ul>
                    <li><a href="/tools/time">/tools/time</a> - текущее время через сервис</li>
                    <li><a href="/tools/date">/tools/date</a> - текущая дата через сервис</li>
                    <li><a href="/tools/info">/tools/info</a> - диагностическая информация</li>
                    <li><a href="/tools/time?trace=true">/tools/time?trace=true</a> - ветка UseWhen</li>
                    <li><a href="/anything?format=plain">/anything?format=plain</a> - ветка MapWhen</li>
                    <li><a href="/secure/report">/secure/report</a> - защищенный маршрут без токена</li>
                    <li><a href="/secure/report?token=portal-secure-key">/secure/report?token=portal-secure-key</a> - защищенный маршрут с токеном</li>
                    <li><a href="/env">/env</a> - данные IWebHostEnvironment</li>
                    <li><a href="/di/services">/di/services</a> - список сервисов IServiceCollection</li>
                    <li><a href="/unknown">/unknown</a> - проверка 404</li>
                </ul>
                <p>В консоли выводятся startup-этапы и записи inline middleware до и после <code>next</code>.</p>
            </main>
        </body>
        </html>
        """;
}

internal sealed record ServiceInfo(string ServiceType, string Lifetime, string ImplementationType);
