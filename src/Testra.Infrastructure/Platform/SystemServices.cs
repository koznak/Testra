using Testra.Application.Abstractions.System;

namespace Testra.Infrastructure.Platform;

public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}

public sealed class AppDataPathProvider : IAppDataPathProvider
{
    private readonly string _root;

    public AppDataPathProvider()
    {
        var overridePath = Environment.GetEnvironmentVariable("TESTRA_DATA_HOME");
        _root = string.IsNullOrWhiteSpace(overridePath)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Testra")
            : Path.GetFullPath(overridePath);
        Directory.CreateDirectory(_root);
        Directory.CreateDirectory(GetLogsPath());
        Directory.CreateDirectory(GetExportsPath());
    }

    public string GetRootPath() => _root;

    public string GetDatabasePath() => Path.Combine(_root, "testra.db");

    public string GetLogsPath() => Path.Combine(_root, "logs");

    public string GetExportsPath() => Path.Combine(_root, "exports");
}
