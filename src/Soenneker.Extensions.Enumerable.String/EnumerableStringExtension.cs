using Soenneker.Extensions.String;
using Soenneker.Utils.PooledStringBuilders;
using System;
using System.Collections.Generic;
using System.Diagnostics.Contracts;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Soenneker.Extensions.Spans.ReadOnly.Strings;

namespace Soenneker.Extensions.Enumerable.String;

/// <summary>
/// A collection of helpful enumerable string extension methods.
/// </summary>
public static class EnumerableStringExtension
{
    private const StringComparison _ord = StringComparison.Ordinal;
    private const StringComparison _ordIgnore = StringComparison.OrdinalIgnoreCase;

    private static readonly StringComparer _ordinalIgnoreCase = StringComparer.OrdinalIgnoreCase;

    /// <summary>
    /// Converts each id into a (PartitionKey, DocumentId) tuple via <see cref="StringExtension.ToSplitId(string)"/>.
    /// </summary>
    /// <returns>Converts each id into a (PartitionKey, DocumentId) tuple via <see cref="StringExtension.ToSplitId(string)"/>.</returns>
    [Pure]
    public static List<(string PartitionKey, string DocumentId)> ToSplitIds(this IEnumerable<string> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);

        // Fast paths
        if (ids is string[] arr)
        {
            var result = new List<(string PartitionKey, string DocumentId)>(arr.Length);

            for (int i = 0; i < arr.Length; i++)
                result.Add(arr[i].ToSplitId());

            return result;
        }

        if (ids is List<string> list)
        {
            var result = new List<(string PartitionKey, string DocumentId)>(list.Count);
            Span<string> span = CollectionsMarshal.AsSpan(list);

            for (int i = 0; i < span.Length; i++)
                result.Add(span[i].ToSplitId());

            return result;
        }

        // Single fallback (no duplicated foreach blocks)
        int capacity = (ids.TryGetNonEnumeratedCount(out int count) && count > 0) ? count : 0;
        var fallback = capacity > 0 ? new List<(string PartitionKey, string DocumentId)>(capacity) : [];

        foreach (string id in ids)
            fallback.Add(id.ToSplitId());

        return fallback;
    }

    /// <summary>
    /// Returns <c>true</c> if any element contains <paramref name="part"/> using ordinal comparisons.
    /// </summary>
    /// <returns><c>true</c> if any element contains <paramref name="part"/> using ordinal comparisons.</returns>
    [Pure]
    public static bool ContainsAPart(this IEnumerable<string>? enumerable, string part, bool ignoreCase = true)
    {
        if (enumerable is null || part.IsNullOrEmpty())
            return false;

        if (enumerable is ICollection<string> { Count: 0 })
            return false;

        StringComparison comparison = ignoreCase ? _ordIgnore : _ord;

        // Collapse the branching: same perf characteristics, less duplication.
        if (enumerable is string[] arr)
            return ReadOnlySpanStringExtension.ContainsAPart(arr, part, comparison);

        if (enumerable is List<string> list)
            return ReadOnlySpanStringExtension.ContainsAPart(CollectionsMarshal.AsSpan(list), part, comparison);

        foreach (string? current in enumerable)
        {
            if (current is not null && current.IndexOf(part, comparison) >= 0)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Equivalent to <see cref="ToSeparatedString{T}(IEnumerable{T}?, char, bool)"/> with a comma separator.
    /// </summary>
    /// <returns>A value equivalent to <see cref="ToSeparatedString{T}(IEnumerable{T}?, char, bool)"/> with a comma separator.</returns>
    [Pure]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static string ToCommaSeparatedString<T>(this IEnumerable<T>? enumerable, bool includeSpace = false)
    {
        return ToSeparatedString(enumerable, ',', includeSpace);
    }

    /// <summary>
    /// Fast-path join for <typeparamref name="T"/> that implements <see cref="ISpanFormattable"/>.
    /// Avoids boxing that can occur in the unconstrained join overload.
    /// </summary>
    /// <returns>Fast-path join for <typeparamref name="T"/> that implements <see cref="ISpanFormattable"/>. Avoids boxing that can occur in the unconstrained join overload.</returns>
    [Pure]
    public static string ToSeparatedStringFormattable<T>(this IEnumerable<T>? enumerable, char separator, bool includeSpace = false) where T : ISpanFormattable
    {
        if (enumerable is null)
            return string.Empty;

        if (enumerable is ICollection<T> { Count: 0 })
            return string.Empty;

        if (enumerable is T[] arr)
            return JoinFormattables(arr, separator, includeSpace);

        if (enumerable is List<T> list)
            return JoinFormattables(CollectionsMarshal.AsSpan(list), separator, includeSpace);

        int initialCapacity = GetInitialJoinCapacity(enumerable);
        var psb = new PooledStringBuilder(initialCapacity);
        bool disposed = false;

        try
        {
            bool wroteAny = false;

            foreach (T item in enumerable)
            {
                if (wroteAny)
                {
                    if (includeSpace)
                        psb.Append(separator, ' ');
                    else
                        psb.Append(separator);
                }
                else
                {
                    wroteAny = true;
                }

                psb.Append(item);
            }

            if (!wroteAny)
            {
                psb.Dispose();
                disposed = true;
                return string.Empty;
            }

            disposed = true;
            return psb.ToStringAndDispose();
        }
        finally
        {
            if (!disposed)
                psb.Dispose();
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string JoinFormattables<T>(ReadOnlySpan<T> span, char separator, bool includeSpace) where T : ISpanFormattable
    {
        if (span.Length == 0)
            return string.Empty;

        int initialCapacity = GetJoinCapacity<T>(span.Length);
        using var psb = new PooledStringBuilder(initialCapacity);

        psb.Append(span[0]);

        for (int i = 1; i < span.Length; i++)
        {
            if (includeSpace)
                psb.Append(separator, ' ');
            else
                psb.Append(separator);

            psb.Append(span[i]);
        }

        return psb.ToString();
    }

    /// <summary>
    /// Joins the elements into a single string using <paramref name="separator"/> (optionally followed by a space).
    /// Null items match <see cref="string.Join(string?, IEnumerable{string?})"/> semantics (treated as empty).
    /// </summary>
    /// <returns>Joins the elements into a single string using <paramref name="separator"/> (optionally followed by a space). Null items match <see cref="string.Join(string?, IEnumerable{string?})"/> semantics (treated as empty).</returns>
    [Pure]
    public static string ToSeparatedString<T>(this IEnumerable<T>? enumerable, char separator, bool includeSpace = false)
    {
        if (enumerable is null)
            return string.Empty;

        if (enumerable is ICollection<T> { Count: 0 })
            return string.Empty;

        // Closed value-type instantiations fold these tests and avoid per-element boxing.
        if (typeof(T) == typeof(int))
            return ToSeparatedStringFormattable((IEnumerable<int>)(object)enumerable, separator, includeSpace);
        if (typeof(T) == typeof(long))
            return ToSeparatedStringFormattable((IEnumerable<long>)(object)enumerable, separator, includeSpace);
        if (typeof(T) == typeof(double))
            return ToSeparatedStringFormattable((IEnumerable<double>)(object)enumerable, separator, includeSpace);
        if (typeof(T) == typeof(decimal))
            return ToSeparatedStringFormattable((IEnumerable<decimal>)(object)enumerable, separator, includeSpace);
        if (typeof(T) == typeof(float))
            return ToSeparatedStringFormattable((IEnumerable<float>)(object)enumerable, separator, includeSpace);
        if (typeof(T) == typeof(uint))
            return ToSeparatedStringFormattable((IEnumerable<uint>)(object)enumerable, separator, includeSpace);
        if (typeof(T) == typeof(ulong))
            return ToSeparatedStringFormattable((IEnumerable<ulong>)(object)enumerable, separator, includeSpace);
        if (typeof(T) == typeof(short))
            return ToSeparatedStringFormattable((IEnumerable<short>)(object)enumerable, separator, includeSpace);
        if (typeof(T) == typeof(ushort))
            return ToSeparatedStringFormattable((IEnumerable<ushort>)(object)enumerable, separator, includeSpace);
        if (typeof(T) == typeof(byte))
            return ToSeparatedStringFormattable((IEnumerable<byte>)(object)enumerable, separator, includeSpace);
        if (typeof(T) == typeof(sbyte))
            return ToSeparatedStringFormattable((IEnumerable<sbyte>)(object)enumerable, separator, includeSpace);
        if (typeof(T) == typeof(Guid))
            return ToSeparatedStringFormattable((IEnumerable<Guid>)(object)enumerable, separator, includeSpace);
        if (typeof(T) == typeof(DateTime))
            return ToSeparatedStringFormattable((IEnumerable<DateTime>)(object)enumerable, separator, includeSpace);
        if (typeof(T) == typeof(DateTimeOffset))
            return ToSeparatedStringFormattable((IEnumerable<DateTimeOffset>)(object)enumerable, separator, includeSpace);
        if (typeof(T) == typeof(DateOnly))
            return ToSeparatedStringFormattable((IEnumerable<DateOnly>)(object)enumerable, separator, includeSpace);
        if (typeof(T) == typeof(TimeOnly))
            return ToSeparatedStringFormattable((IEnumerable<TimeOnly>)(object)enumerable, separator, includeSpace);
        if (typeof(T) == typeof(TimeSpan))
            return ToSeparatedStringFormattable((IEnumerable<TimeSpan>)(object)enumerable, separator, includeSpace);
        if (typeof(T) == typeof(char))
            return ToSeparatedStringFormattable((IEnumerable<char>)(object)enumerable, separator, includeSpace);

        // Tight string fast-paths
        if (typeof(T) == typeof(string))
        {
            if (includeSpace && separator == ',' && enumerable is IEnumerable<string?> strings)
                return string.Join(", ", strings);

            if (!includeSpace && enumerable is IEnumerable<string?> s1)
                return string.Join(separator, s1);

            if (enumerable is string?[] arr)
                return ReadOnlySpanStringExtension.JoinStrings(arr, separator, includeSpace);

            if (enumerable is List<string?> list)
                return ReadOnlySpanStringExtension.JoinStrings(CollectionsMarshal.AsSpan(list), separator, includeSpace);
        }

        int initialCapacity = GetInitialJoinCapacity(enumerable);
        var psb = new PooledStringBuilder(initialCapacity);
        bool disposed = false;

        try
        {
            bool wroteAny = false;

            foreach (T item in enumerable)
            {
                if (wroteAny)
                {
                    if (includeSpace)
                        psb.Append(separator, ' ');
                    else
                        psb.Append(separator);
                }
                else
                {
                    wroteAny = true;
                }

                if (item is null)
                    continue;

                if (item is string s)
                {
                    psb.Append(s);
                    continue;
                }

                // Note: for value-types, "is ISpanFormattable" boxes.
                if (item is ISpanFormattable sf)
                {
                    AppendFormattable(ref psb, sf);
                    continue;
                }

                psb.Append(item.ToString());
            }

            if (!wroteAny)
            {
                psb.Dispose();
                disposed = true;
                return string.Empty;
            }

            disposed = true;
            return psb.ToStringAndDispose();
        }
        finally
        {
            if (!disposed)
                psb.Dispose();
        }
    }

    /// <summary>
    /// Lazily converts each string in the sequence to lowercase.
    /// </summary>
    /// <param name="enumerable">The strings to convert.</param>
    /// <returns>A lazy sequence of lowercase strings.</returns>
    [Pure]
    public static IEnumerable<string> ToLower(this IEnumerable<string> enumerable)
    {
        ArgumentNullException.ThrowIfNull(enumerable);

        foreach (string? str in enumerable)
            yield return str?.ToLowerInvariantFast() ?? "";
    }

    /// <summary>
    /// Lazily converts each string in the sequence to uppercase.
    /// </summary>
    /// <param name="enumerable">The strings to convert.</param>
    /// <returns>A lazy sequence of uppercase strings.</returns>
    [Pure]
    public static IEnumerable<string> ToUpper(this IEnumerable<string> enumerable)
    {
        ArgumentNullException.ThrowIfNull(enumerable);

        foreach (string? str in enumerable)
            yield return str?.ToUpperInvariantFast() ?? "";
    }

    /// <summary>
    /// Materializes the sequence into an ordinal, case-insensitive hash set.
    /// </summary>
    /// <param name="source">The source sequence or query.</param>
    /// <returns>An ordinal, case-insensitive set.</returns>
    [Pure]
    public static HashSet<string> ToHashSetIgnoreCase(this IEnumerable<string> source)
    {
        ArgumentNullException.ThrowIfNull(source);

        if (source is HashSet<string> hs && Equals(hs.Comparer, StringComparer.OrdinalIgnoreCase))
            return new HashSet<string>(hs, StringComparer.OrdinalIgnoreCase);

        if (source.TryGetNonEnumeratedCount(out int count) && count == 0)
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        HashSet<string> hashSet = count > 0
            ? new HashSet<string>(count, StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (source is string[] arr)
        {
            for (int i = 0; i < arr.Length; i++)
                hashSet.Add(arr[i]);

            return hashSet;
        }

        if (source is List<string> list)
        {
            Span<string> span = CollectionsMarshal.AsSpan(list);

            for (int i = 0; i < span.Length; i++)
                hashSet.Add(span[i]);

            return hashSet;
        }

        foreach (string item in source)
            hashSet.Add(item);

        return hashSet;
    }

    /// <summary>
    /// Removes null or empty strings from the <paramref name="source"/>.
    /// </summary>
    /// <returns>Removes null or empty strings from the <paramref name="source"/>.</returns>
    [Pure]
    public static IEnumerable<string> ExceptNullOrEmpty(this IEnumerable<string?> source)
    {
        ArgumentNullException.ThrowIfNull(source);

        foreach (string? str in source)
        {
            if (str.HasContent())
                yield return str!;
        }
    }

    /// <summary>
    /// Removes null or white space strings from the <paramref name="source"/>.
    /// </summary>
    /// <returns>Removes null or white space strings from the <paramref name="source"/>.</returns>
    [Pure]
    public static IEnumerable<string> ExceptNullOrWhiteSpace(this IEnumerable<string?> source)
    {
        ArgumentNullException.ThrowIfNull(source);

        foreach (string? str in source)
        {
            if (!str.IsNullOrWhiteSpace())
                yield return str!;
        }
    }

    /// <summary>
    /// Lazily removes duplicate strings using ordinal, case-insensitive comparison.
    /// </summary>
    /// <param name="source">The source sequence or query.</param>
    /// <returns>A sequence containing the first occurrence of each case-insensitive value.</returns>
    [Pure]
    public static IEnumerable<string> DistinctIgnoreCase(this IEnumerable<string> source)
    {
        return source is HashSet<string> unique && ReferenceEquals(unique.Comparer, _ordinalIgnoreCase)
            ? NonNullValues(unique)
            : DistinctCore(source);
    }

    private static IEnumerable<string> NonNullValues(HashSet<string> unique)
    {
        foreach (string? value in unique)
        {
            if (value is not null)
                yield return value;
        }
    }

    private static IEnumerable<string> DistinctCore(IEnumerable<string> source)
    {
        ArgumentNullException.ThrowIfNull(source);

        // Keep the first two distinct values inline for short and duplicate-heavy sequences.
        string? first = null;
        string? second = null;
        HashSet<string>? seen = null;

        bool IsNew(string value)
        {
            if (seen is not null)
                return seen.Add(value);

            if (first is null)
            {
                first = value;
                return true;
            }

            if (_ordinalIgnoreCase.Equals(first, value))
                return false;

            if (second is null)
            {
                second = value;
                return true;
            }

            if (_ordinalIgnoreCase.Equals(second, value))
                return false;

            seen = new HashSet<string>(_ordinalIgnoreCase) { first, second, value };
            first = second = null;
            return true;
        }

        // Grow once after seven unique values, without penalizing short or duplicate-heavy reads.
        if (source is string[] arr)
        {
            for (int i = 0; i < arr.Length; i++)
            {
                string? str = arr[i];
                if (i == 7 && seen is { Count: 7 })
                    seen.EnsureCapacity(Math.Min(arr.Length, 128));

                if (str is not null && IsNew(str))
                    yield return str;
            }

            yield break;
        }

        if (source is List<string> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                string? str = list[i];
                if (i == 7 && seen is { Count: 7 })
                    seen.EnsureCapacity(Math.Min(list.Count, 128));

                if (str is not null && IsNew(str))
                    yield return str;
            }

            yield break;
        }

        foreach (string? str in source)
        {
            if (str is not null && IsNew(str))
                yield return str;
        }
    }

    /// <summary>
    /// Determines whether any string in the sequence starts with the supplied prefix, ignoring case.
    /// </summary>
    /// <param name="source">The source sequence or query.</param>
    /// <param name="prefix">The prefix to test.</param>
    /// <returns>True when at least one element starts with the prefix.</returns>
    [Pure]
    public static bool StartsWithIgnoreCase(this IEnumerable<string> source, string prefix)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(prefix);

        if (source is string[] arr)
        {
            for (int i = 0; i < arr.Length; i++)
            {
                string? str = arr[i];
                if (str is not null && str.StartsWith(prefix, _ordIgnore))
                    return true;
            }

            return false;
        }

        if (source is List<string> list)
        {
            Span<string> span = CollectionsMarshal.AsSpan(list);

            for (int i = 0; i < span.Length; i++)
            {
                string? str = span[i];
                if (str is not null && str.StartsWith(prefix, _ordIgnore))
                    return true;
            }

            return false;
        }

        foreach (string? str in source)
        {
            if (str is not null && str.StartsWith(prefix, _ordIgnore))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Determines whether any string in the sequence ends with the supplied suffix, ignoring case.
    /// </summary>
    /// <param name="source">The source sequence or query.</param>
    /// <param name="suffix">The suffix to test.</param>
    /// <returns>True when at least one element ends with the suffix.</returns>
    [Pure]
    public static bool EndsWithIgnoreCase(this IEnumerable<string> source, string suffix)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(suffix);

        if (source is string[] arr)
        {
            for (int i = 0; i < arr.Length; i++)
            {
                string? str = arr[i];
                if (str is not null && str.EndsWith(suffix, _ordIgnore))
                    return true;
            }

            return false;
        }

        if (source is List<string> list)
        {
            Span<string> span = CollectionsMarshal.AsSpan(list);

            for (int i = 0; i < span.Length; i++)
            {
                string? str = span[i];
                if (str is not null && str.EndsWith(suffix, _ordIgnore))
                    return true;
            }

            return false;
        }

        foreach (string? str in source)
        {
            if (str is not null && str.EndsWith(suffix, _ordIgnore))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Determines whether the sequence contains the supplied string using case-insensitive comparison.
    /// </summary>
    /// <param name="source">The source sequence or query.</param>
    /// <param name="value">The string to locate.</param>
    /// <returns>True when a case-insensitive match is present.</returns>
    [Pure]
    public static bool ContainsIgnoreCase(this IEnumerable<string> source, string value)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(value);

        if (source is HashSet<string> hs && ReferenceEquals(hs.Comparer, _ordinalIgnoreCase))
            return hs.Contains(value);

        if (source is string[] arr)
        {
            for (int i = 0; i < arr.Length; i++)
            {
                string? str = arr[i];
                if (str is not null && _ordinalIgnoreCase.Equals(str, value))
                    return true;
            }

            return false;
        }

        if (source is List<string> list)
        {
            Span<string> span = CollectionsMarshal.AsSpan(list);

            for (int i = 0; i < span.Length; i++)
            {
                string? str = span[i];
                if (str is not null && _ordinalIgnoreCase.Equals(str, value))
                    return true;
            }

            return false;
        }

        foreach (string? str in source)
        {
            if (str is not null && _ordinalIgnoreCase.Equals(str, value))
                return true;
        }

        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int GetJoinCapacity<T>(int count)
    {
        // Size common wide formats to avoid retrying TryFormat as the buffer grows.
        int width = typeof(T) == typeof(Guid) ? 38 :
                    typeof(T) == typeof(DateTimeOffset) ? 32 :
                    typeof(T) == typeof(DateTime) ? 24 :
                    typeof(T) == typeof(DateOnly) || typeof(T) == typeof(TimeOnly) || typeof(T) == typeof(TimeSpan) ? 12 : 4;
        return Math.Clamp(Math.Min(count, 1024) * width, 128, 4096);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int GetInitialJoinCapacity<T>(IEnumerable<T> enumerable)
    {
        if (enumerable.TryGetNonEnumeratedCount(out int count) && count > 0)
            return GetJoinCapacity<T>(count);

        return 128;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void AppendFormattable(ref PooledStringBuilder psb, ISpanFormattable value, ReadOnlySpan<char> format = default,
        IFormatProvider? provider = null)
    {
        int hint = 32;

        while (true)
        {
            Span<char> span = psb.AppendSpan(hint);

            if (value.TryFormat(span, out int written, format, provider))
            {
                psb.Shrink(hint - written);
                return;
            }

            psb.Shrink(hint);

            if (hint >= (1 << 20))
            {
                psb.Append(value.ToString());
                return;
            }

            hint <<= 1;
        }
    }
}