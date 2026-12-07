using Kyberware.Cli.Rules;
using Kyberware.Domain.Routing;

namespace Kyberware.Cli.Tests.Rules;

public sealed class RulesValidatorTests
{
    [Fact]
    public void Valid_rules_have_no_problems()
    {
        Assert.Empty(RulesValidator.Validate(RuleSamples.Autumn(), null, null));
    }

    [Fact]
    public void Server_checks_are_reported_with_the_server_paths_and_the_file_lines()
    {
        const string yaml = """
            rules:
              - id: a
                when: {platform: [ios]}
                then: {action: web}
              - id: a
                when: {platform: [android]}
                then: {action: app_or_store}
            """;
        RulesParseResult parsed = RulesYaml.Read(yaml);

        IReadOnlyList<RuleProblem> problems = RulesValidator.Validate(parsed.Rules!, null, parsed.SourceMap);

        Assert.Equal(
            [
                new RuleProblem(
                    "rules",
                    "A default rule is required: exactly one rule must omit \"when\" so that every client resolves to a target.",
                    1,
                    1,
                    RuleProblemSource.Validator),
                new RuleProblem("rules[0].then.url", "The \"web\" action requires an absolute http or https url.", 4, 5, RuleProblemSource.Validator),
                new RuleProblem("rules[1].id", "Duplicate rule id \"a\"; ids must be unique within a link.", 5, 5, RuleProblemSource.Validator),
                new RuleProblem(
                    "rules[1].then.store_url",
                    "The \"app_or_store\" and \"store_only\" actions require an absolute http or https store_url.",
                    7,
                    5,
                    RuleProblemSource.Validator),
            ],
            problems);
    }

    [Fact]
    public void Empty_list_is_refused_for_a_link()
    {
        RuleProblem problem = Assert.Single(RulesValidator.Validate([], null, null));

        Assert.Equal(
            new RuleProblem(
                "rules",
                "The list holds no rules. An empty list would reset the link to one web rule to its target URL; write that rule instead.",
                null,
                null,
                RuleProblemSource.Shape),
            problem);
    }

    [Fact]
    public void Empty_list_means_no_rules_for_a_template()
    {
        Assert.Empty(RulesValidator.Validate([], null, null, allowEmpty: true));
    }

    [Fact]
    public void Condition_with_nothing_in_it_is_refused()
    {
        RuleCondition empty = new()
        {
            Platform = [],
            OsVersion = new VersionPredicate(),
            TimeWindow = new TimeWindowPredicate { HoursUtc = [] },
            Ab = [],
        };

        RuleProblem problem = Assert.Single(RulesValidator.Validate(RuleSamples.WithCondition(empty), null, null));

        Assert.Equal(
            new RuleProblem(
                "rules[0].when",
                "This rule has an empty \"when\", so it matches every client and the rules after it never match. "
                + "Remove \"when\" to make it the default rule, or add a condition.",
                null,
                null,
                RuleProblemSource.Lint),
            problem);
    }

    [Theory]
    [InlineData("platform", "iphone", "\"iphone\" is not a platform the server knows, so this rule never matches. Use ios, android, desktop, other or unknown.")]
    [InlineData("channel", "instagram", "\"instagram\" is not a channel the server knows, so this rule never matches. Use one of: unknown, browser, crawler, in_app_fb, in_app_ig, in_app_tiktok, in_app_linkedin, in_app_snapchat, in_app_x, in_app_whatsapp, in_app_telegram, in_app_pinterest, in_app_other, app.")]
    [InlineData("country", "CZE", "\"CZE\" is not a two-letter ISO 3166-1 country code, so this rule never matches. Use CZ.")]
    [InlineData("country", "svk", "\"svk\" is not a two-letter ISO 3166-1 country code, so this rule never matches. Use SK.")]
    [InlineData("country", "Czechia", "\"Czechia\" is not a two-letter ISO 3166-1 country code, so this rule never matches. Use two letters such as SK.")]
    [InlineData("country", "S1", "\"S1\" is not a two-letter ISO 3166-1 country code, so this rule never matches. Use two letters such as SK.")]
    [InlineData("language", "english", "\"english\" is not a language code, so this rule never matches. Use a code such as en or sk.")]
    [InlineData("language", "1-SK", "\"1-SK\" is not a language code, so this rule never matches. Use a code such as en or sk.")]
    [InlineData("region", "", "An empty value never matches.")]
    [InlineData("platform", " ", "An empty value never matches.")]
    [InlineData("country", "", "An empty value never matches.")]
    [InlineData("language", "", "An empty value never matches.")]
    [InlineData("channel", "", "An empty value never matches.")]
    public void Values_that_never_match_are_lint_problems(string field, string value, string message)
    {
        RuleProblem problem = Assert.Single(RulesValidator.Validate(RuleSamples.WithCondition(Condition(field, value)), null, null));

        Assert.Equal(new RuleProblem("rules[0].when." + field + "[0]", message, null, null, RuleProblemSource.Lint), problem);
    }

    [Theory]
    [InlineData("platform", "IOS")]
    [InlineData("channel", "In_App_IG")]
    [InlineData("country", "sk")]
    [InlineData("language", "pt")]
    [InlineData("language", "fil")]
    [InlineData("region", "Bratislava Region")]
    public void Values_the_engine_matches_are_accepted(string field, string value)
    {
        Assert.Empty(RulesValidator.Validate(RuleSamples.WithCondition(Condition(field, value)), null, null));
    }

    [Theory]
    [InlineData("eq", "abc")]
    [InlineData("gte", "")]
    [InlineData("lt", "beta")]
    public void Versions_the_server_cannot_compare_are_lint_problems(string bound, string value)
    {
        VersionPredicate predicate = bound switch
        {
            "eq" => new VersionPredicate { Eq = value },
            "gte" => new VersionPredicate { Gte = value },
            _ => new VersionPredicate { Lt = value },
        };
        RoutingRule[] rules =
        [
            RuleSamples.Web("os", new RuleCondition { OsVersion = predicate }),
            RuleSamples.Web("app", new RuleCondition { AppVersion = predicate }),
            RuleSamples.Default(),
        ];

        IReadOnlyList<RuleProblem> problems = RulesValidator.Validate(rules, null, null);

        string message = "\"" + value + "\" is not a version such as 17 or 17.4.1.";
        Assert.Equal(
            [
                new RuleProblem("rules[0].when.os_version." + bound, message, null, null, RuleProblemSource.Lint),
                new RuleProblem("rules[1].when.app_version." + bound, message, null, null, RuleProblemSource.Lint),
            ],
            problems);
    }

    [Fact]
    public void Lint_covers_only_the_rules_it_is_asked_to()
    {
        RoutingRule[] rules =
        [
            RuleSamples.Web("old", new RuleCondition { Country = ["CZE"] }),
            RuleSamples.Web("new", new RuleCondition { Country = ["SVK"] }),
            RuleSamples.Default(),
        ];

        RuleProblem problem = Assert.Single(RulesValidator.Validate(rules, index => index == 1, null));

        Assert.Equal("rules[1].when.country[0]", problem.Path);
    }

    [Fact]
    public void Lint_scope_does_not_narrow_the_server_checks()
    {
        RoutingRule[] rules = [RuleSamples.Web("only", new RuleCondition { Country = ["CZE"] })];

        RuleProblem problem = Assert.Single(RulesValidator.Validate(rules, static _ => false, null));

        Assert.Equal(RuleProblemSource.Validator, problem.Source);
    }

    [Theory]
    [InlineData("sk-SK", "sk")]
    [InlineData("SK_sk", "sk")]
    [InlineData("zh-Hant-TW", "zh")]
    public void Language_with_a_subtag_gets_advice(string value, string primary)
    {
        RuleProblem problem = Assert.Single(RulesValidator.Validate(RuleSamples.WithCondition(Condition("language", value)), null, null));

        Assert.Equal(
            new RuleProblem(
                "rules[0].when.language[0]",
                "Only the language part counts: \"" + value + "\" matches every " + primary
                + " client. Write " + primary + ".",
                null,
                null,
                RuleProblemSource.Advice),
            problem);
        Assert.False(problem.IsBlocking);
    }

    [Theory]
    [InlineData("country", " SK")]
    [InlineData("platform", "ios ")]
    [InlineData("region", " Bratislava ")]
    [InlineData("channel", " browser")]
    public void Value_with_spaces_around_it_gets_advice(string field, string value)
    {
        RuleProblem problem = Assert.Single(RulesValidator.Validate(RuleSamples.WithCondition(Condition(field, value)), null, null));

        Assert.Equal(
            new RuleProblem(
                "rules[0].when." + field + "[0]",
                "\"" + value + "\" has spaces around it; the edge ignores them. Remove them.",
                null,
                null,
                RuleProblemSource.Advice),
            problem);
        Assert.False(problem.IsBlocking);
    }

    [Fact]
    public void Advice_follows_the_lint_scope()
    {
        RoutingRule[] rules = [RuleSamples.Web("old", new RuleCondition { Language = ["sk-SK"] }), RuleSamples.Default()];

        Assert.Empty(RulesValidator.Validate(rules, static _ => false, null));
    }

    [Fact]
    public void Problems_are_sorted_by_rule_and_then_by_position()
    {
        const string yaml = """
            rules:
              - id: a
                when:
                  country: [CZE]
                  platform: [iphone]
                then: {action: web, url: "https://example.com/a"}
              - id: b
                when:
                  language: [english]
                then: {action: web}
              - id: c
                then: {action: web, url: "https://example.com"}
            """;
        RulesParseResult parsed = RulesYaml.Read(yaml);

        IReadOnlyList<RuleProblem> problems = RulesValidator.Validate(parsed.Rules!, null, parsed.SourceMap);

        Assert.Equal(
            ["rules[0].when.country[0]", "rules[0].when.platform[0]", "rules[1].when.language[0]", "rules[1].then.url"],
            problems.Select(problem => problem.Path));
        Assert.Equal([4, 5, 9, 10], problems.Select(problem => problem.Line ?? 0));
    }

    private static RuleCondition Condition(string field, string value) => field switch
    {
        "platform" => new RuleCondition { Platform = [value] },
        "country" => new RuleCondition { Country = [value] },
        "region" => new RuleCondition { Region = [value] },
        "language" => new RuleCondition { Language = [value] },
        "channel" => new RuleCondition { Channel = [value] },
        _ => throw new ArgumentOutOfRangeException(nameof(field), field, null),
    };
}
