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
        _root = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Testra");
        Directory.CreateDirectory(_root);
        Directory.CreateDirectory(GetLogsPath());
        Directory.CreateDirectory(GetExportsPath());
    }

    public string GetRootPath() => _root;

    public string GetDatabasePath() => Path.Combine(_root, "testra.db");

    public string GetLogsPath() => Path.Combine(_root, "logs");

    public string GetExportsPath() => Path.Combine(_root, "exports");
}
