using System.Collections.Concurrent;

namespace NHentaiApi.RateLimiting;

/// <summary>
/// One endpoint's documented rate limits for anonymous and API-key callers.
/// </summary>
internal sealed class EndpointLimits
{
    // Limits are per IP or per key owner, so every client in the process shares one budget per endpoint and tier
    private static readonly ConcurrentDictionary<(EndpointLimits, bool), EndpointRateLimiter> Limiters = new();

    private readonly IReadOnlyList<RateLimit> _anonymous;
    private readonly IReadOnlyList<RateLimit> _authenticated;

    private EndpointLimits(IReadOnlyList<RateLimit> anonymous, IReadOnlyList<RateLimit> authenticated)
    {
        _anonymous = anonymous;
        _authenticated = authenticated;
    }

    public IReadOnlyList<RateLimit> For(bool authenticated) => authenticated ? _authenticated : _anonymous;

    public EndpointRateLimiter GetLimiter(bool authenticated) =>
        Limiters.GetOrAdd((this, authenticated), key => new EndpointRateLimiter(key.Item1.For(key.Item2)));

    /// <summary>
    /// Forgets all budgets and pauses. For tests.
    /// </summary>
    internal static void ResetAll() => Limiters.Clear();

    /// <summary>
    /// Limits that differ by auth state.
    /// </summary>
    private static EndpointLimits Tiered(int anonymousPerMinute, int authenticatedPerMinute) =>
        new([RateLimit.PerMinute(anonymousPerMinute)], [RateLimit.PerMinute(authenticatedPerMinute)]);

    /// <summary>
    /// The same limits whatever the auth state. Endpoints that require auth use these too; anonymous calls to them
    /// fail with 401 anyway.
    /// </summary>
    private static EndpointLimits Flat(params RateLimit[] limits) => new(limits, limits);

    // From the "Rate limits" section of each endpoint in https://nhentai.net/api/v2/docs. Where an endpoint lists
    // both a per-IP and a per-key-owner limit, an API-key caller is subject to both. The root, cdn and config
    // endpoints document no limits.

    public static readonly EndpointLimits Galleries = Tiered(15, 30);
    public static readonly EndpointLimits GalleriesByTag = Tiered(15, 30);
    public static readonly EndpointLimits PopularGalleries = Flat(RateLimit.PerMinute(8));
    public static readonly EndpointLimits RandomGallery = Tiered(20, 30);
    public static readonly EndpointLimits Gallery = Tiered(20, 45);
    public static readonly EndpointLimits RelatedGalleries = Tiered(12, 30);
    public static readonly EndpointLimits FavoriteStatus = Flat(RateLimit.PerMinute(15));
    public static readonly EndpointLimits AddFavorite = Flat(RateLimit.PerMinute(15));
    public static readonly EndpointLimits RemoveFavorite = Flat(RateLimit.PerMinute(15));
    public static readonly EndpointLimits GallerySuggestions = Flat(RateLimit.PerMinute(60));
    public static readonly EndpointLimits SuggestionBacklog = Flat(RateLimit.PerMinute(60));
    public static readonly EndpointLimits NewTags = Flat(RateLimit.PerMinute(60));
    public static readonly EndpointLimits ArchiveDownload = Flat(RateLimit.PerMinutes(10, 5));
    public static readonly EndpointLimits TorrentDownload = Flat(RateLimit.PerMinute(5));
    public static readonly EndpointLimits TagsByIds = Flat(RateLimit.PerMinute(15));
    public static readonly EndpointLimits TagSearch = Flat(RateLimit.PerMinute(30));
    public static readonly EndpointLimits TagsByType = Tiered(15, 30);
    public static readonly EndpointLimits TagBySlug = Tiered(15, 30);
    public static readonly EndpointLimits TaxonomyLinkServices = Flat(RateLimit.PerMinute(120));
    public static readonly EndpointLimits TaxonomySuggestions = Flat(RateLimit.PerMinute(120));
    public static readonly EndpointLimits TaxonomyStats = Flat(RateLimit.PerMinute(30));
    public static readonly EndpointLimits ResolvedTaxonomySuggestions = Flat(RateLimit.PerMinute(90));
    public static readonly EndpointLimits TaxonomySuggestion = Flat(RateLimit.PerMinute(120));
    public static readonly EndpointLimits TaxonomyComments = Flat(RateLimit.PerMinute(120));
    public static readonly EndpointLimits TaxonomyExamples = Flat(RateLimit.PerMinute(120));
    public static readonly EndpointLimits TaxonomyEdits = Flat(RateLimit.PerMinute(120));
    public static readonly EndpointLimits GalleryComments = Tiered(30, 60);
    public static readonly EndpointLimits GalleryCommentCount = Tiered(12, 20);
    public static readonly EndpointLimits Search = Tiered(10, 20);
    public static readonly EndpointLimits CurrentUser = Flat(RateLimit.PerMinute(45));
    public static readonly EndpointLimits Favorites = Flat(RateLimit.PerMinute(15));
    public static readonly EndpointLimits RandomFavorite = Flat(RateLimit.PerMinute(15));
    public static readonly EndpointLimits Blacklist = Flat(RateLimit.PerMinute(15));
    public static readonly EndpointLimits UpdateBlacklist = Flat(RateLimit.PerMinutes(20, 15));
    public static readonly EndpointLimits BlacklistIds = Flat(RateLimit.PerMinute(45));
    public static readonly EndpointLimits UserProfile = Tiered(5, 10);
}
