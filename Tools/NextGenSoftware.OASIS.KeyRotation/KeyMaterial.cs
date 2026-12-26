using System.Security.Cryptography;
using System.Text;

namespace NextGenSoftware.OASIS.KeyRotation;

/// <summary>Reads a secret without echoing it.</summary>
internal interface ISecretPrompt
{
    string? Read(string label);
}

/// <summary>Hidden console input: no character is echoed. Redirected input is read one line per secret.</summary>
internal sealed class ConsoleSecretPrompt : ISecretPrompt
{
    public string? Read(string label)
    {
        Console.Error.Write(label + " (input hidden): ");

        if (Console.IsInputRedirected)
        {
            string? line = Console.In.ReadLine();
            Console.Error.WriteLine();
            return line;
        }

        var buffer = new StringBuilder();

        while (true)
        {
            ConsoleKeyInfo key = Console.ReadKey(intercept: true);

            if (key.Key == ConsoleKey.Enter)
                break;

            if (key.Key == ConsoleKey.Backspace)
            {
                if (buffer.Length > 0)
                    buffer.Length--;
                continue;
            }

            if (!char.IsControl(key.KeyChar))
                buffer.Append(key.KeyChar);
        }

        Console.Error.WriteLine();
        return buffer.ToString();
    }
}

/// <summary>The old and new Rijndael256Key values. Never printed, logged or written anywhere.</summary>
internal sealed class KeyMaterial
{
    /// <summary>The runbook generates 128 hex characters (64 random bytes); anything shorter than 32 characters is refused.</summary>
    internal const int MinimumNewKeyLength = 32;

    private KeyMaterial(string oldKey, string? newKey)
    {
        OldKey = oldKey;
        NewKey = newKey;
    }

    public string OldKey { get; }

    public string? NewKey { get; }

    /// <summary>
    /// Reads the keys from the named environment variables, or from hidden input with <paramref name="prompt"/>.
    /// The new key may be omitted only for a rotation dry run.
    /// </summary>
    internal static (KeyMaterial? Keys, string? ErrorCode, string? Error) Read(RotationOptions options, Func<string, string?> environment, ISecretPrompt prompt)
    {
        bool newKeyRequired = options.Execute || options.IsRollback;
        string? oldKey;
        string? newKey;

        if (options.Prompt)
        {
            oldKey = prompt.Read("Old Rijndael256Key");
            newKey = prompt.Read(newKeyRequired ? "New Rijndael256Key" : "New Rijndael256Key (empty to skip)");
        }
        else
        {
            oldKey = environment(options.OldKeyVariable);
            newKey = environment(options.NewKeyVariable);
        }

        if (string.IsNullOrWhiteSpace(oldKey))
            return (null, "OLD_KEY_REQUIRED", options.Prompt ? "The old key is required." : $"Set {options.OldKeyVariable} to the old key.");

        if (string.IsNullOrEmpty(newKey))
        {
            if (newKeyRequired)
                return (null, "NEW_KEY_REQUIRED", options.Prompt ? "The new key is required." : $"Set {options.NewKeyVariable} to the new key.");

            return (new KeyMaterial(oldKey, null), null, null);
        }

        if (newKey.Length < MinimumNewKeyLength || string.IsNullOrWhiteSpace(newKey) || newKey.Trim() != newKey)
            return (null, "NEW_KEY_WEAK", $"The new key must be at least {MinimumNewKeyLength} characters with no surrounding whitespace.");

        if (Same(oldKey, newKey))
            return (null, "KEYS_IDENTICAL", "The old and new keys are the same.");

        return (new KeyMaterial(oldKey, newKey), null, null);
    }

    /// <summary>Which supplied key the DNA's own key equals: "old", "new", "neither", or "empty".</summary>
    internal string Match(string? dnaKey)
    {
        if (string.IsNullOrEmpty(dnaKey))
            return "empty";

        if (Same(dnaKey, OldKey))
            return "old";

        return NewKey != null && Same(dnaKey, NewKey) ? "new" : "neither";
    }

    private static bool Same(string a, string b)
        => CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(a)), SHA256.HashData(Encoding.UTF8.GetBytes(b)));
}
