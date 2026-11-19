using System.Net;
using System.Text.Json;
using NicheImageRipper.Sdk.Configuration;

namespace NicheImageRipper.Sdk.Tests;

public class SkipRuleTest
{
    private const string Url = "https://cdn.example.com/files/image.jpg";

    private static SkipRuleCondition Condition(SkipRuleField field, SkipRuleOperator op, string value,
                                               bool negate = false) =>
        new() { Field = field, Operator = op, Value = value, Negate = negate };

    private static SkipRule Rule(SkipRuleMatchMode match, params SkipRuleCondition[] conditions) =>
        new() { Name = "test", Match = match, Conditions = [..conditions] };

    [Theory]
    [InlineData(SkipRuleField.Url, SkipRuleOperator.Contains, "/FILES/", true)]
    [InlineData(SkipRuleField.Url, SkipRuleOperator.StartsWith, "https://cdn.", true)]
    [InlineData(SkipRuleField.Url, SkipRuleOperator.EndsWith, ".png", false)]
    [InlineData(SkipRuleField.Url, SkipRuleOperator.Equals, Url, true)]
    [InlineData(SkipRuleField.Url, SkipRuleOperator.Regex, @"image\.(jpg|png)$", true)]
    [InlineData(SkipRuleField.Host, SkipRuleOperator.Equals, "cdn.example.com", true)]
    [InlineData(SkipRuleField.Host, SkipRuleOperator.Contains, "files", false)]
    [InlineData(SkipRuleField.Site, SkipRuleOperator.Equals, "Pixiv", true)]
    [InlineData(SkipRuleField.StatusCode, SkipRuleOperator.Equals, "404", false)]
    [InlineData(SkipRuleField.StatusCode, SkipRuleOperator.Equals, "404, 400-403", true)]
    [InlineData(SkipRuleField.StatusCode, SkipRuleOperator.StartsWith, "4", true)]
    public void Condition_MatchesField(SkipRuleField field, SkipRuleOperator op, string value, bool expected)
    {
        var condition = Condition(field, op, value);

        Assert.Equal(expected, condition.IsMatch(HttpStatusCode.Forbidden, Url, "pixiv"));
        Assert.Equal(!expected, Condition(field, op, value, negate: true).IsMatch(HttpStatusCode.Forbidden, Url, "pixiv"));
    }

    [Theory]
    [InlineData(SkipRuleMatchMode.All, HttpStatusCode.Forbidden, true)]
    [InlineData(SkipRuleMatchMode.All, HttpStatusCode.NotFound, false)]
    [InlineData(SkipRuleMatchMode.Any, HttpStatusCode.NotFound, true)]
    public void Rule_CombinesConditions(SkipRuleMatchMode match, HttpStatusCode statusCode, bool expected)
    {
        var rule = Rule(match,
            Condition(SkipRuleField.Url, SkipRuleOperator.Contains, "cdn.example"),
            Condition(SkipRuleField.StatusCode, SkipRuleOperator.Equals, "403"));

        Assert.Equal(expected, rule.IsMatch(statusCode, Url, "pixiv"));
    }

    [Fact]
    public void Rule_WithoutConditionsOrDisabled_NeverMatches()
    {
        Assert.False(Rule(SkipRuleMatchMode.All).IsMatch(HttpStatusCode.Forbidden, Url, "pixiv"));

        var disabled = Rule(SkipRuleMatchMode.All, Condition(SkipRuleField.Url, SkipRuleOperator.Contains, "cdn"));
        disabled.Enabled = false;
        Assert.False(disabled.IsMatch(HttpStatusCode.Forbidden, Url, "pixiv"));
    }

    [Theory]
    [InlineData(SkipRuleField.Url, SkipRuleOperator.Contains, "", false)]
    [InlineData(SkipRuleField.Url, SkipRuleOperator.Regex, "(unclosed", false)]
    [InlineData(SkipRuleField.StatusCode, SkipRuleOperator.Equals, "403, abc", false)]
    [InlineData(SkipRuleField.StatusCode, SkipRuleOperator.Equals, "500-400", false)]
    [InlineData(SkipRuleField.StatusCode, SkipRuleOperator.Equals, "403,500-599", true)]
    public void Validate_RejectsBadValues(SkipRuleField field, SkipRuleOperator op, string value, bool valid)
    {
        var rule = Rule(SkipRuleMatchMode.All, Condition(field, op, value));

        Assert.Equal(valid, rule.Validate() is null);
    }

    [Fact]
    public void InvalidRegex_DoesNotMatchOrThrow()
    {
        var condition = Condition(SkipRuleField.Url, SkipRuleOperator.Regex, "(unclosed");

        Assert.False(condition.IsMatch(HttpStatusCode.Forbidden, Url, "pixiv"));
    }

    [Fact]
    public void RoundTripsThroughJson_WithEnumNames()
    {
        var config = new GeneralConfig
        {
            SkipRules =
            [
                Rule(SkipRuleMatchMode.Any, Condition(SkipRuleField.Host, SkipRuleOperator.Regex, "cdn", negate: true)),
            ],
        };

        var json = JsonSerializer.Serialize(config);
        var loaded = JsonSerializer.Deserialize<GeneralConfig>(json)!;

        Assert.Contains("\"Match\":\"Any\"", json);
        var condition = Assert.Single(Assert.Single(loaded.SkipRules).Conditions);
        Assert.Equal(SkipRuleField.Host, condition.Field);
        Assert.Equal(SkipRuleOperator.Regex, condition.Operator);
        Assert.True(condition.Negate);
    }
}
