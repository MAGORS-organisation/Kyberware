using System.Globalization;
using Kyberware.Domain.Primitives;
using Kyberware.Domain.Routing;

namespace Kyberware.Cli.Rules;

/// <summary>
/// Checks a set of routing rules before it is sent (§3.3): the server's own validation, then the
/// lint for values the server stores but that can never match, then advice that never blocks.
/// </summary>
/// <remarks>
/// <para>
/// The mirror is <see cref="RoutingRuleValidator"/> itself, the code the server runs, so the CLI
/// refuses exactly what the server would refuse and with the same paths.
/// </para>
/// <para>
/// The lint compares the way the routing engine does: platform and channel names ignoring case
/// and surrounding white space, countries as two letters, languages by their primary subtag. A
/// value it reports would be stored by the server and silently never match a client.
/// </para>
/// </remarks>
internal static class RulesValidator
{
    /// <summary>The message for an empty list of link rules.</summary>
    public const string EmptyListMessage =
        "The list holds no rules. An empty list would reset the link to one web rule to its target URL; write that rule instead.";

    /// <summary>The message for a <c>when</c> with no condition in it.</summary>
    public const string EmptyConditionMessage =
        "This rule has an empty \"when\", so it matches every client and the rules after it never match. "
        + "Remove \"when\" to make it the default rule, or add a condition.";

    /// <summary>The message for a blank list entry.</summary>
    public const string BlankValueMessage = "An empty value never matches.";

    /// <summary>Checks rules.</summary>
    /// <param name="rules">The rules.</param>
    /// <param name="lint">
    /// Which rules the lint and the advice look at, by 0-based index; <see langword="null"/> for
    /// every rule. The server's own checks always cover every rule.
    /// </param>
    /// <param name="map">Where the rules are in their file, for line numbers; <see langword="null"/> when they come from no file.</param>
    /// <param name="allowEmpty">
    /// Whether an empty list is acceptable, as it is for a template (no rules); for a link it would
    /// reset the rules to one web rule, so it is refused.
    /// </param>
    /// <returns>
    /// The problems sorted by rule and position, <see cref="RuleProblemSource.Advice"/> entries
    /// included; empty when the rules can be sent as they are.
    /// </returns>
    public static IReadOnlyList<RuleProblem> Validate(
        IReadOnlyList<RoutingRule> rules, Func<int, bool>? lint, RulesSourceMap? map, bool allowEmpty = false)
    {
        ArgumentNullException.ThrowIfNull(rules);

        List<RuleProblem> problems = [];
        if (rules.Count == 0)
        {
            if (!allowEmpty)
            {
                problems.Add(At(map, RulesSchema.RulesKey, EmptyListMessage, RuleProblemSource.Shape));
            }

            return problems;
        }

        foreach (RoutingValidationError error in RoutingRuleValidator.Validate(rules))
        {
            problems.Add(At(map, error.Path, error.Message, RuleProblemSource.Validator));
        }

        for (int i = 0; i < rules.Count; i++)
        {
            if (rules[i]?.When is { } when && (lint is null || lint(i)))
            {
                LintCondition(when, Path(i), map, problems);
            }
        }

        return RuleProblemFormatter.Sort(problems);
    }

    /// <summary>Lints one condition.</summary>
    /// <param name="when">The condition.</param>
    /// <param name="path">The path of the condition, <c>rules[i].when</c>.</param>
    /// <param name="map">The source map, or <see langword="null"/>.</param>
    /// <param name="problems">Receives the problems.</param>
    private static void LintCondition(RuleCondition when, string path, RulesSourceMap? map, List<RuleProblem> problems)
    {
        if (IsEmpty(when))
        {
            problems.Add(At(map, path, EmptyConditionMessage, RuleProblemSource.Lint));
        }

        LintList(when.Platform, path + ".platform", map, problems, value => ClientVocabulary.IsPlatform(value)
            ? null
            : "\"" + value + "\" is not a platform the server knows, so this rule never matches. Use "
                + ClientVocabulary.PlatformList + ".");

        LintList(when.Country, path + ".country", map, problems, CountryProblem);

        LintList(when.Region, path + ".region", map, problems, static _ => null);

        LintList(when.Language, path + ".language", map, problems, LanguageProblem);

        LintList(when.Channel, path + ".channel", map, problems, value => ClientVocabulary.IsChannel(value)
            ? null
            : "\"" + value + "\" is not a channel the server knows, so this rule never matches. Use one of: "
                + ClientVocabulary.ChannelList + ".");

        LintVersion(when.OsVersion, path + ".os_version", map, problems);
        LintVersion(when.AppVersion, path + ".app_version", map, problems);

        if (when.Language is { } languages)
        {
            for (int k = 0; k < languages.Length; k++)
            {
                if (LanguageAdvice(languages[k]) is { } advice)
                {
                    problems.Add(At(map, Item(path + ".language", k), advice, RuleProblemSource.Advice));
                }
            }
        }
    }

    /// <summary>
    /// Lints the entries of one list: a blank entry never matches; a value the check refuses never
    /// matches; a valid value with spaces around it gets advice.
    /// </summary>
    /// <param name="values">The list, or <see langword="null"/>.</param>
    /// <param name="path">The path of the list.</param>
    /// <param name="map">The source map, or <see langword="null"/>.</param>
    /// <param name="problems">Receives the problems.</param>
    /// <param name="check">Returns the lint message for a non-blank value, or <see langword="null"/> when it can match.</param>
    private static void LintList(
        string?[]? values, string path, RulesSourceMap? map, List<RuleProblem> problems, Func<string, string?> check)
    {
        if (values is null)
        {
            return;
        }

        for (int k = 0; k < values.Length; k++)
        {
            string itemPath = Item(path, k);
            string? value = values[k];
            if (string.IsNullOrWhiteSpace(value))
            {
                problems.Add(At(map, itemPath, BlankValueMessage, RuleProblemSource.Lint));
            }
            else if (check(value) is { } message)
            {
                problems.Add(At(map, itemPath, message, RuleProblemSource.Lint));
            }
            else if (!string.Equals(value, value.Trim(), StringComparison.Ordinal))
            {
                problems.Add(At(
                    map,
                    itemPath,
                    "\"" + value + "\" has spaces around it; the edge ignores them. Remove them.",
                    RuleProblemSource.Advice));
            }
        }
    }

    /// <summary>Lints the bounds of a version predicate.</summary>
    /// <param name="predicate">The predicate, or <see langword="null"/>.</param>
    /// <param name="path">The path of the predicate.</param>
    /// <param name="map">The source map, or <see langword="null"/>.</param>
    /// <param name="problems">Receives the problems.</param>
    private static void LintVersion(VersionPredicate? predicate, string path, RulesSourceMap? map, List<RuleProblem> problems)
    {
        if (predicate is null)
        {
            return;
        }

        LintBound(predicate.Eq, path + ".eq", map, problems);
        LintBound(predicate.Gt, path + ".gt", map, problems);
        LintBound(predicate.Gte, path + ".gte", map, problems);
        LintBound(predicate.Lt, path + ".lt", map, problems);
        LintBound(predicate.Lte, path + ".lte", map, problems);
    }

    /// <summary>Lints one version bound.</summary>
    /// <param name="value">The bound, or <see langword="null"/> when unset.</param>
    /// <param name="path">The path of the bound.</param>
    /// <param name="map">The source map, or <see langword="null"/>.</param>
    /// <param name="problems">Receives the problems.</param>
    private static void LintBound(string? value, string path, RulesSourceMap? map, List<RuleProblem> problems)
    {
        if (value is not null && !VersionComparer.TryNormalize(value, out _))
        {
            problems.Add(At(map, path, "\"" + value + "\" is not a version such as 17 or 17.4.1.", RuleProblemSource.Lint));
        }
    }

    /// <summary>The lint message for a country that is not two ASCII letters.</summary>
    /// <param name="value">The non-blank value.</param>
    /// <returns>The message, or <see langword="null"/> for a two-letter code.</returns>
    private static string? CountryProblem(string value)
    {
        string trimmed = value.Trim();
        if (trimmed.Length == 2 && char.IsAsciiLetter(trimmed[0]) && char.IsAsciiLetter(trimmed[1]))
        {
            return null;
        }

        string suggestion = CountryCodes.FromAlpha3(trimmed) is { } alpha2 ? alpha2 : "two letters such as SK";
        return "\"" + value + "\" is not a two-letter ISO 3166-1 country code, so this rule never matches. Use " + suggestion + ".";
    }

    /// <summary>The lint message for a language whose primary subtag is not 2 or 3 ASCII letters.</summary>
    /// <param name="value">The non-blank value.</param>
    /// <returns>The message, or <see langword="null"/> for a language code.</returns>
    private static string? LanguageProblem(string value) =>
        PrimarySubtag(value) is not null
            ? null
            : "\"" + value + "\" is not a language code, so this rule never matches. Use a code such as en or sk.";

    /// <summary>The advice for a valid language written with a subtag, such as <c>sk-SK</c>.</summary>
    /// <param name="value">The value, or <see langword="null"/>.</param>
    /// <returns>The advice, or <see langword="null"/>.</returns>
    private static string? LanguageAdvice(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || PrimarySubtag(value) is not { } primary)
        {
            return null;
        }

        string trimmed = value.Trim();
        if (trimmed.Length == primary.Length)
        {
            return null;
        }

        return "Only the language part counts: \"" + value + "\" matches every " + primary
            + " client. Write " + primary + ".";
    }

    /// <summary>The primary subtag of a language value, as the routing engine cuts it.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The primary subtag in lower case when it is 2 or 3 ASCII letters, else <see langword="null"/>.</returns>
    internal static string? PrimarySubtag(string value)
    {
        ReadOnlySpan<char> span = value.AsSpan().Trim();
        int separator = span.IndexOfAny('-', '_');
        ReadOnlySpan<char> primary = separator < 0 ? span : span[..separator];
        if (primary.Length is < 2 or > 3)
        {
            return null;
        }

        foreach (char c in primary)
        {
            if (!char.IsAsciiLetter(c))
            {
                return null;
            }
        }

        return primary.ToString().ToLowerInvariant();
    }

    /// <summary>
    /// Whether a condition holds no constraint at all: every list empty, no version bound, no time
    /// component and no variant.
    /// </summary>
    /// <param name="when">The condition.</param>
    /// <returns><see langword="true"/> when the condition matches every client.</returns>
    private static bool IsEmpty(RuleCondition when) =>
        IsEmpty(when.Platform)
        && IsEmpty(when.Country)
        && IsEmpty(when.Region)
        && IsEmpty(when.Language)
        && IsEmpty(when.Channel)
        && IsEmpty(when.OsVersion)
        && IsEmpty(when.AppVersion)
        && (when.TimeWindow is null
            || (when.TimeWindow.From is null
                && when.TimeWindow.To is null
                && IsEmpty(when.TimeWindow.HoursUtc)
                && IsEmpty(when.TimeWindow.DaysOfWeekUtc)))
        && IsEmpty(when.Ab);

    /// <summary>Whether a list is absent or empty.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="values">The list.</param>
    /// <returns><see langword="true"/> for <see langword="null"/> or no items.</returns>
    private static bool IsEmpty<T>(T[]? values) => values is null || values.Length == 0;

    /// <summary>Whether a version predicate is absent or has no bound.</summary>
    /// <param name="predicate">The predicate.</param>
    /// <returns><see langword="true"/> when it constrains nothing.</returns>
    private static bool IsEmpty(VersionPredicate? predicate) =>
        predicate is null
        || (predicate.Eq is null && predicate.Gt is null && predicate.Gte is null && predicate.Lt is null && predicate.Lte is null);

    /// <summary>Creates a problem with the position from the source map.</summary>
    /// <param name="map">The source map, or <see langword="null"/>.</param>
    /// <param name="path">The path.</param>
    /// <param name="message">The message.</param>
    /// <param name="source">The source.</param>
    /// <returns>The problem.</returns>
    internal static RuleProblem At(RulesSourceMap? map, string path, string message, RuleProblemSource source)
    {
        (int Line, int Column)? position = map?.Find(path);
        return new RuleProblem(path, message, position?.Line, position?.Column, source);
    }

    /// <summary>The path of a rule's condition.</summary>
    /// <param name="index">The 0-based rule index.</param>
    /// <returns><c>rules[index].when</c>.</returns>
    private static string Path(int index) => string.Create(CultureInfo.InvariantCulture, $"rules[{index}].when");

    /// <summary>The path of a list item.</summary>
    /// <param name="path">The path of the list.</param>
    /// <param name="index">The 0-based index.</param>
    /// <returns><c>path[index]</c>.</returns>
    private static string Item(string path, int index) => string.Create(CultureInfo.InvariantCulture, $"{path}[{index}]");
}
