namespace Testra.Application.Abstractions.Security;

public interface IOAuthTokens
{
    Task ForgetAsync(string profile);

    Task<string?> GetAsync(string? profile, Guid? collectionId, Uri destination,
        bool interactive, CancellationToken cancellationToken);
}
