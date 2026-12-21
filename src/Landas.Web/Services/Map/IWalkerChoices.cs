namespace Landas.Web.Services.Map;

/// <summary>The saved places and walking needs of one account, in the form the map screens use.</summary>
public interface IWalkerChoices
{
    Task<WalkerChoices> GetAsync(Guid userId, CancellationToken cancellationToken);
}

public sealed record WalkerChoices(MapNeeds? Needs, IReadOnlyList<MapPlace> SavedPlaces)
{
    public static readonly WalkerChoices None = new(null, []);
}

/// <summary>Used until saved places and needs are stored on the account.</summary>
public sealed class NoWalkerChoices : IWalkerChoices
{
    public Task<WalkerChoices> GetAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult(WalkerChoices.None);
}
