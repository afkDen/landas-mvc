namespace Landas.Web.Services.Console;

/// <summary>An area an officer may open. <paramref name="Codes"/> holds the area and every area inside it.</summary>
public sealed record ConsoleArea(string Code, string Name, bool IsDemo, IReadOnlyList<string> Codes);

/// <summary>One choice in the area list.</summary>
public sealed record AreaChoice(string Code, string Name, bool IsDemo);

/// <summary>Which areas an officer can open in the console.</summary>
public interface IConsoleAreas
{
    Task<IReadOnlyList<AreaChoice>> ListAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The area with this code, or null when it is not theirs. Without a code: the area of theirs with the most
    /// confirmed barriers.
    /// </summary>
    Task<ConsoleArea?> FindAsync(Guid userId, string? code, CancellationToken cancellationToken = default);
}
