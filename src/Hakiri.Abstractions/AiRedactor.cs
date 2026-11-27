using System.Text.RegularExpressions;

namespace Hakiri.Ai;

public interface IAiRedactor
{
    string Redact(string? text);
}

/// <summary>
/// Removes known secret values, URL user-info and common token shapes. The library uses this before any log,
/// transcript, diagnostic or audit record; consumers may add their own patterns through <see cref="AiPolicy"/>.
/// </summary>
public sealed class AiRedactor : IAiRedactor
{
    private static readonly Regex UserInfo = new(
        @"(?<scheme>\b[A-Za-z][A-Za-z0-9+.-]*://)[^/\s'""@]+@",
        RegexOptions.Compiled);

    private static readonly Regex CommonTokens = new(
        @"\bgh[pousr]_[A-Za-z0-9]{20,}|\bgithub_pat_[A-Za-z0-9_]{20,}|\bglpat-[A-Za-z0-9_-]{16,}|\bAKIA[0-9A-Z]{16}\b|\bsk-[A-Za-z0-9_-]{20,}\b",
        RegexOptions.Compiled);

    private readonly IReadOnlyList<string> _secrets;
    private readonly IReadOnlyList<Regex> _patterns;

    public AiRedactor(IEnumerable<string>? secrets = null, IEnumerable<string>? patterns = null)
    {
        _secrets = (secrets ?? []).Where(s => !string.IsNullOrWhiteSpace(s) && s.Length >= 8)
            .Distinct(StringComparer.Ordinal).ToList();
        _patterns = (patterns ?? []).Select(p => new Regex(p, RegexOptions.Compiled)).ToList();
    }

    public AiRedactor(AiPolicy policy) : this(policy.SecretValues, policy.RedactPatterns)
    {
    }

    public string Redact(string? text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        var value = CommonTokens.Replace(UserInfo.Replace(text, "${scheme}***@"), "***");
        foreach (var secret in _secrets)
            value = value.Replace(secret, "***", StringComparison.Ordinal);
        foreach (var pattern in _patterns)
            value = pattern.Replace(value, "***");
        return value;
    }
}
