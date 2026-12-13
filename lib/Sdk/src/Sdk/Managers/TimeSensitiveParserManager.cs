using NicheImageRipper.Sdk.SiteParsing;
using NicheImageRipper.Sdk.Utility;

namespace NicheImageRipper.Sdk.Managers;

/// <summary>
/// File-backed store for link lists cached by <see cref="SiteParsing.TimeSensitiveHtmlParser"/> subclasses
/// during their original <c>Parse()</c> call, so a later <c>UpdateLinks</c> refresh can resume from them.
/// Safe to use from concurrent rips.
/// </summary>
public sealed class TimeSensitiveParserStateManager : ITimeSensitiveParserStateManager
{
    private static string StatePath => AppData.GetPath("time_sensitive_parser_state.json");

    public static ITimeSensitiveParserStateManager Instance { get; } = new TimeSensitiveParserStateManager();

    // Guards State and the file, so concurrent rips can't corrupt either
    private readonly Lock _lock = new();

    private Dictionary<string, List<string>> State { get; }

    private TimeSensitiveParserStateManager()
    {
        State = File.Exists(StatePath)
            ? JsonUtility.Deserialize<Dictionary<string, List<string>>>(StatePath) ??
              new Dictionary<string, List<string>>()
            : new Dictionary<string, List<string>>();
    }

    public void StoreLinks(string parserKey, string ripUrl, IReadOnlyList<string> links)
    {
        lock (_lock)
        {
            State[Key(parserKey, ripUrl)] = links.ToList();
            Save();
        }
    }

    /// <summary>A copy of the stored links, so callers can't change them out from under the store.</summary>
    public List<string>? GetLinks(string parserKey, string ripUrl)
    {
        lock (_lock)
        {
            return State.GetValueOrDefault(Key(parserKey, ripUrl))?.ToList();
        }
    }

    public bool HasLinks(string ripUrl)
    {
        lock (_lock)
        {
            return State.Keys.Any(key => IsKeyFor(key, ripUrl));
        }
    }

    public void RemoveLinks(string ripUrl)
    {
        lock (_lock)
        {
            var keys = State.Keys.Where(key => IsKeyFor(key, ripUrl)).ToList();
            if (keys.Count == 0)
            {
                return;
            }

            foreach (var key in keys)
            {
                State.Remove(key);
            }

            Save();
        }
    }

    private static string Key(string parserKey, string ripUrl) => $"{parserKey}:{ripUrl}";

    private static bool IsKeyFor(string key, string ripUrl) => key.EndsWith($":{ripUrl}", StringComparison.Ordinal);

    private void Save() => JsonUtility.Serialize(StatePath, State);
}
