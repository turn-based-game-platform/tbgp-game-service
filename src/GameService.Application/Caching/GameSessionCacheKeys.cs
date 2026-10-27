using Platform.Shared.Caching;

namespace TurnBasedGame.GameService.Application.Caching;

/// <summary>
/// Type-safe cache key for a game session (no magic strings), built on the platform
/// <see cref="CacheKey"/> convention → <c>game:session:v2:{id}</c>. Evicted on every
/// session mutation (turn / rollback / force-finish) by the after-commit behavior.
/// The <c>v2</c> segment is the cached DTO's shape version (v2: board/config are structured JSON, were
/// JSON-encoded strings) — bump it whenever the cached shape changes, so an old entry is never read.
/// </summary>
public static class GameSessionCacheKeys
{
    /// <summary>TTL fallback; invalidation on write is the primary freshness path.</summary>
    public static readonly TimeSpan Ttl = TimeSpan.FromMinutes(5);

    private const string ShapeVersion = "v2";

    /// <summary>Key for a session fetched by id → <c>game:session:v2:{id}</c>.</summary>
    public static string ById(Guid sessionId) => CacheKey.Of("game", "session", ShapeVersion, sessionId.ToString());
}
