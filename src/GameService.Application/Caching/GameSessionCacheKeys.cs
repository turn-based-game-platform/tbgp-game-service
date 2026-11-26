using Platform.Shared.Caching;

namespace TurnBasedGame.GameService.Application.Caching;

/// <summary>
/// Type-safe cache key for a game session (no magic strings), built on the platform
/// <see cref="CacheKey"/> convention → <c>game:session:{id}</c>. Evicted on every
/// session mutation (turn / rollback / force-finish) by the after-commit behavior.
/// A cached entry carries the shape of its type, so a reader of another shape takes it as a miss: the key holds no
/// version of its own.
/// </summary>
public static class GameSessionCacheKeys
{
    /// <summary>TTL fallback; invalidation on write is the primary freshness path.</summary>
    public static readonly TimeSpan Ttl = TimeSpan.FromMinutes(5);

    /// <summary>Key for a session fetched by id → <c>game:session:{id}</c>.</summary>
    public static string ById(Guid sessionId) => CacheKey.Of("game", "session", sessionId.ToString());
}
