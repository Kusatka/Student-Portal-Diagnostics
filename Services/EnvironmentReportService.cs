namespace StudentPortal.Diagnostics.Services;

public class EnvironmentReportService : IEnvironmentReportService
{
    private readonly IWebHostEnvironment _environment;

    public EnvironmentReportService(IWebHostEnvironment environment)
    {
        _environment = environment;
    }

    public string GetEnvironmentReport()
    {
        var report = $"""
            Environment Information:
            EnvironmentName: {_environment.EnvironmentName}
            ApplicationName: {_environment.ApplicationName}
            ContentRootPath: {_environment.ContentRootPath}
            WebRootPath: {_environment.WebRootPath ?? "(not configured)"}
            """;
        return report;
    }
}
