using System.Net;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace NicheImageRipper.Sdk.Configuration;

/// <summary>
///     A user-defined rule that skips a download when it fails with an HTTP error, instead of retrying it or counting
///     it as a failure. Only checked when no site-specific error handler handles the response.
/// </summary>
public sealed class SkipRule
{
    public string Name { get; set; } = "";
    public bool Enabled { get; set; } = true;

    /// <summary>Whether every condition or just one has to hold.</summary>
    public SkipRuleMatchMode Match { get; set; } = SkipRuleMatchMode.All;

    public List<SkipRuleCondition> Conditions { get; set; } = [];

    /// <summary>A rule without conditions never matches, so an empty rule can't skip everything.</summary>
    public bool IsMatch(HttpStatusCode statusCode, string url, string siteName)
    {
        if (!Enabled || Conditions.Count == 0)
        {
            return false;
        }

        return Match == SkipRuleMatchMode.Any
            ? Conditions.Any(c => c.IsMatch(statusCode, url, siteName))
            : Conditions.All(c => c.IsMatch(statusCode, url, siteName));
    }

    /// <returns>Why the rule is invalid, or null if it's fine.</returns>
    public string? Validate()
    {
        if (Conditions.Count == 0)
        {
            return "Add at least one condition.";
        }

        for (var i = 0; i < Conditions.Count; i++)
        {
            if (Conditions[i].Validate() is { } error)
            {
                return $"Condition {i + 1}: {error}";
            }
        }

        return null;
    }
}

[JsonConverter(typeof(JsonStringEnumConverter<SkipRuleMatchMode>))]
public enum SkipRuleMatchMode
{
    All,
    Any,
}

[JsonConverter(typeof(JsonStringEnumConverter<SkipRuleField>))]
public enum SkipRuleField
{
    /// <summary>The full URL being downloaded.</summary>
    Url,

    /// <summary>The host of the URL being downloaded, e.g. <c>i.example.com</c>.</summary>
    Host,

    /// <summary>The parser name of the site being ripped, e.g. <c>pixiv</c>.</summary>
    Site,

    /// <summary>The response's status code.</summary>
    StatusCode,
}

[JsonConverter(typeof(JsonStringEnumConverter<SkipRuleOperator>))]
public enum SkipRuleOperator
{
    /// <summary>
    ///     For <see cref="SkipRuleField.StatusCode"/>, the value is a comma-separated list of codes and ranges, e.g.
    ///     <c>403, 404, 500-599</c>.
    /// </summary>
    Equals,
    Contains,
    StartsWith,
    EndsWith,
    Regex,
}

public sealed class SkipRuleCondition
{
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(250);

    private Tuple<string, Regex>? _regex;

    public SkipRuleField Field { get; set; } = SkipRuleField.Url;
    public SkipRuleOperator Operator { get; set; } = SkipRuleOperator.Contains;
    public string Value { get; set; } = "";

    /// <summary>Inverts the condition: it holds when the comparison doesn't.</summary>
    public bool Negate { get; set; }

    public bool IsMatch(HttpStatusCode statusCode, string url, string siteName)
    {
        var code = (int) statusCode;
        var matched = Field == SkipRuleField.StatusCode && Operator == SkipRuleOperator.Equals
            ? StatusCodeListContains(Value, code)
            : Compare(GetFieldValue(Field, code, url, siteName));
        return matched != Negate;
    }

    /// <returns>Why the condition is invalid, or null if it's fine.</returns>
    public string? Validate()
    {
        if (string.IsNullOrWhiteSpace(Value))
        {
            return "Value is empty.";
        }

        if (Field == SkipRuleField.StatusCode && Operator == SkipRuleOperator.Equals &&
            !TryParseStatusCodeList(Value, out _))
        {
            return $"'{Value}' isn't a list of status codes or ranges (e.g. 403, 404, 500-599).";
        }

        if (Operator == SkipRuleOperator.Regex)
        {
            try
            {
                _ = new Regex(Value, RegexOptions.None, RegexTimeout);
            }
            catch (ArgumentException e)
            {
                return $"Invalid regex: {e.Message}";
            }
        }

        return null;
    }

    private bool Compare(string fieldValue)
    {
        const StringComparison comparison = StringComparison.OrdinalIgnoreCase;
        return Operator switch
        {
            SkipRuleOperator.Equals => string.Equals(fieldValue, Value, comparison),
            SkipRuleOperator.Contains => fieldValue.Contains(Value, comparison),
            SkipRuleOperator.StartsWith => fieldValue.StartsWith(Value, comparison),
            SkipRuleOperator.EndsWith => fieldValue.EndsWith(Value, comparison),
            SkipRuleOperator.Regex => RegexIsMatch(fieldValue),
            _ => false,
        };
    }

    private bool RegexIsMatch(string input)
    {
        try
        {
            // One reference so concurrent downloads never see a pattern paired with another value's regex
            var cached = _regex;
            if (cached is null || cached.Item1 != Value)
            {
                cached = Tuple.Create(Value,
                    new Regex(Value, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeout));
                _regex = cached;
            }

            return cached.Item2.IsMatch(input);
        }
        catch (Exception e) when (e is ArgumentException or RegexMatchTimeoutException)
        {
            return false;
        }
    }

    private static string GetFieldValue(SkipRuleField field, int statusCode, string url, string siteName) =>
        field switch
        {
            SkipRuleField.Url => url,
            SkipRuleField.Host => Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host : "",
            SkipRuleField.Site => siteName,
            SkipRuleField.StatusCode => statusCode.ToString(),
            _ => "",
        };

    private static bool StatusCodeListContains(string list, int code) =>
        TryParseStatusCodeList(list, out var ranges) && ranges.Any(r => code >= r.Min && code <= r.Max);

    private static bool TryParseStatusCodeList(string list, out List<(int Min, int Max)> ranges)
    {
        ranges = [];
        foreach (var part in list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var bounds = part.Split('-', StringSplitOptions.TrimEntries);
            if (bounds.Length is < 1 or > 2 ||
                !int.TryParse(bounds[0], out var min) ||
                !int.TryParse(bounds[^1], out var max) ||
                min > max)
            {
                return false;
            }

            ranges.Add((min, max));
        }

        return ranges.Count > 0;
    }
}
