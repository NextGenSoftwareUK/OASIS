using System;
using System.Text;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

/// <summary>Wire-independent Redis state comparisons. Tokens bind exact bytes to a key;
/// they are not monotonic revisions and do not detect ABA or provide multi-key transactions.</summary>
public static class RedisStateComparison
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private const string RevisionPrefix = "redis-state-v1:";
    public const string ReplaceScript = "if redis.call('GET',KEYS[1]) ~= ARGV[1] then return 0 end redis.call('SET',KEYS[1],ARGV[2]) return 1";
    public const string DeleteScript = "if redis.call('GET',KEYS[1]) ~= ARGV[1] then return 0 end return redis.call('DEL',KEYS[1])";

    /// <summary>All keys are checked before any is written; Redis runs a script without interleaving, and an
    /// append-only file records its writes as one transaction. ARGV holds four values per key: the condition
    /// ("A" absent, "V" equal to the expected value, "*" none), the expected value, the action ("S" set, "D" delete,
    /// "-" none) and the new value. Returns 0 when applied, or the position of the first key that differs.</summary>
    public const string CommitScript = "for i=1,#KEYS do local c=ARGV[4*i-3] local v=redis.call('GET',KEYS[i]) "
        + "if (c=='A' and v) or (c=='V' and v~=ARGV[4*i-2]) then return i end end "
        + "for i=1,#KEYS do local a=ARGV[4*i-1] if a=='S' then redis.call('SET',KEYS[i],ARGV[4*i]) "
        + "elseif a=='D' then redis.call('DEL',KEYS[i]) end end return 0";

    public static string Observe(string key, byte[] value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(value);
        return Header(key) + Convert.ToBase64String(value);
    }

    public static byte[] Expected(string key, string revision)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(revision);
        var header = Header(key);
        if (!revision.StartsWith(header, StringComparison.Ordinal))
            throw new ArgumentException("Redis observation belongs to another key or format.", nameof(revision));
        var encoded = revision.Substring(header.Length);
        var bytes = Convert.FromBase64String(encoded);
        if (Convert.ToBase64String(bytes) != encoded)
            throw new ArgumentException("Redis observation is not canonical.", nameof(revision));
        return bytes;
    }

    public static string PrefixPattern(string prefix)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prefix);
        var pattern = new StringBuilder();
        foreach (var character in prefix)
        {
            if (character is '\\' or '*' or '?' or '[' or ']') pattern.Append('\\');
            pattern.Append(character);
        }
        return pattern.Append('*').ToString();
    }

    private static string Header(string key) => RevisionPrefix + Convert.ToBase64String(Utf8.GetBytes(key)) + ":";
}
