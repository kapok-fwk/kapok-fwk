using System.Reflection;

namespace Kapok.BusinessLayer;

/// <summary>
/// Real, CLR-executable implementations of the string-matching operators, used by
/// <see cref="InMemoryFilterOperatorProvider"/> to build expressions that run under LINQ-to-Objects
/// (unlike <c>EF.Functions.Like</c>, whose body always throws when invoked directly — see finding 2.1
/// in the query-remoting-and-filter-model plan).
/// </summary>
public static class FilterOperatorMethods
{
    public static readonly MethodInfo LikeMethod =
        typeof(FilterOperatorMethods).GetMethod(nameof(Like), BindingFlags.Public | BindingFlags.Static)!;

    public static readonly MethodInfo ContainsMethod =
        typeof(FilterOperatorMethods).GetMethod(nameof(Contains), BindingFlags.Public | BindingFlags.Static)!;

    public static readonly MethodInfo StartsWithMethod =
        typeof(FilterOperatorMethods).GetMethod(nameof(StartsWith), BindingFlags.Public | BindingFlags.Static)!;

    public static readonly MethodInfo EndsWithMethod =
        typeof(FilterOperatorMethods).GetMethod(nameof(EndsWith), BindingFlags.Public | BindingFlags.Static)!;

    internal static readonly MethodInfo SqlLikeMethod =
        typeof(FilterOperatorMethods).GetMethod(nameof(SqlLike), BindingFlags.NonPublic | BindingFlags.Static)!;

    private static StringComparison Comparison(bool caseInsensitive) =>
        caseInsensitive ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    public static bool Contains(string? value, string search, bool caseInsensitive) =>
        value != null && value.Contains(search, Comparison(caseInsensitive));

    public static bool StartsWith(string? value, string search, bool caseInsensitive) =>
        value != null && value.StartsWith(search, Comparison(caseInsensitive));

    public static bool EndsWith(string? value, string search, bool caseInsensitive) =>
        value != null && value.EndsWith(search, Comparison(caseInsensitive));

    /// <summary>
    /// Matches <paramref name="value"/> against a wildcard <paramref name="pattern"/> using Kapok's
    /// DSL wildcard convention: <c>*</c> matches any sequence (incl. empty), <c>?</c> matches exactly
    /// one character, every other character matches itself. There is no escape character — the same
    /// rule <see cref="FilterParsing.FilterExpressionParser"/> already applies to a bare wildcard
    /// filter string.
    /// </summary>
    public static bool Like(string? value, string pattern, bool caseInsensitive)
    {
        if (value == null)
            return false;

        var comparison = caseInsensitive ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return IsMatch(value.AsSpan(), pattern.AsSpan(), comparison);
    }

    private static bool IsMatch(ReadOnlySpan<char> value, ReadOnlySpan<char> pattern, StringComparison comparison)
    {
        // classic wildcard matching (iterative, backtracking on the last seen '*')
        int vPos = 0, pPos = 0;
        int starPPos = -1, starVPos = -1;

        while (vPos < value.Length)
        {
            if (pPos < pattern.Length && (pattern[pPos] == '?' || CharEquals(pattern[pPos], value[vPos], comparison)))
            {
                vPos++;
                pPos++;
            }
            else if (pPos < pattern.Length && pattern[pPos] == '*')
            {
                starPPos = pPos;
                starVPos = vPos;
                pPos++;
            }
            else if (starPPos != -1)
            {
                pPos = starPPos + 1;
                starVPos++;
                vPos = starVPos;
            }
            else
            {
                return false;
            }
        }

        while (pPos < pattern.Length && pattern[pPos] == '*')
            pPos++;

        return pPos == pattern.Length;
    }

    private static bool CharEquals(char a, char b, StringComparison comparison)
    {
        if (comparison == StringComparison.Ordinal)
            return a == b;

        return char.ToUpperInvariant(a) == char.ToUpperInvariant(b);
    }

    /// <summary>
    /// Matches <paramref name="value"/> against a T-SQL style LIKE pattern using the bracket-escape
    /// convention <see cref="FilterParsing.ExpressionHelper.TransformLikeStringToSqlLike"/> produces
    /// (<c>%</c> = any sequence, <c>_</c> = any single character, <c>[%]</c>/<c>[_]</c>/<c>[[]</c>/<c>[]]</c>
    /// = literal). Used only by <see cref="FilterOperatorExpressionRewriter"/> to give an EF-Core-shaped
    /// wildcard expression an in-memory-executable equivalent without needing to invert the escaping —
    /// not part of the public <see cref="IFilterOperatorProvider"/> surface.
    /// </summary>
    internal static bool SqlLike(string? value, string sqlPattern, bool caseInsensitive)
    {
        if (value == null)
            return false;

        var comparison = caseInsensitive ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

        // expand the bracket-escaped pattern into a token list, then reuse the classic wildcard matcher
        // by picking substitute characters (from the Unicode Private Use Area) for the any-sequence/
        // any-char wildcards so a literal '*'/'?' in the original text is never misread as one.
        const char anySeq = '\uE000';
        const char anyChar = '\uE001';

        var normalizedPattern = new System.Text.StringBuilder(sqlPattern.Length);
        int i = 0;
        while (i < sqlPattern.Length)
        {
            char c = sqlPattern[i];
            if (c == '[' && i + 2 < sqlPattern.Length && sqlPattern[i + 2] == ']')
            {
                normalizedPattern.Append(sqlPattern[i + 1]);
                i += 3;
            }
            else if (c == '%')
            {
                normalizedPattern.Append(anySeq);
                i++;
            }
            else if (c == '_')
            {
                normalizedPattern.Append(anyChar);
                i++;
            }
            else
            {
                normalizedPattern.Append(c);
                i++;
            }
        }

        return IsMatch(value.AsSpan(), normalizedPattern.ToString().AsSpan(), comparison, anySeq, anyChar);
    }

    private static bool IsMatch(ReadOnlySpan<char> value, ReadOnlySpan<char> pattern, StringComparison comparison, char anySeq, char anyChar)
    {
        int vPos = 0, pPos = 0;
        int starPPos = -1, starVPos = -1;

        while (vPos < value.Length)
        {
            if (pPos < pattern.Length && (pattern[pPos] == anyChar || CharEquals(pattern[pPos], value[vPos], comparison)))
            {
                vPos++;
                pPos++;
            }
            else if (pPos < pattern.Length && pattern[pPos] == anySeq)
            {
                starPPos = pPos;
                starVPos = vPos;
                pPos++;
            }
            else if (starPPos != -1)
            {
                pPos = starPPos + 1;
                starVPos++;
                vPos = starVPos;
            }
            else
            {
                return false;
            }
        }

        while (pPos < pattern.Length && pattern[pPos] == anySeq)
            pPos++;

        return pPos == pattern.Length;
    }
}
