namespace Testra.Application.Abstractions.System;

public interface IClock
{
    DateTimeOffset UtcNow { get; }
}

public interface IAppDataPathProvider
{
    string GetRootPath();

    string GetDatabasePath();

    string GetLogsPath();

    string GetExportsPath();
}
