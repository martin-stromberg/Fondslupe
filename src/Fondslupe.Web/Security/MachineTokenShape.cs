using System.Text;

namespace Fondslupe.Web.Security;

/// <summary>Detects and masks the exact shape of machine tokens issued by the client-token service.</summary>
internal static class MachineTokenShape
{
    public const string Prefix = "flup_";
    public const int EncodedEntropyLength = 43;
    public const string MaskedToken = "flup_***";

    /// <summary>Returns true when the value contains a complete machine-token-shaped substring.</summary>
    /// <param name="value">The attacker-controlled or otherwise sensitive string to inspect.</param>
    /// <returns>True when a complete machine-token-shaped substring is present; otherwise false.</returns>
    public static bool Contains(string value)
    {
        var index = value.IndexOf(Prefix, StringComparison.OrdinalIgnoreCase);
        while (index >= 0)
        {
            if (IsTokenAt(value, index))
            {
                return true;
            }

            index = value.IndexOf(Prefix, index + 1, StringComparison.OrdinalIgnoreCase);
        }

        return false;
    }

    /// <summary>
    /// Replaces every complete machine-token-shaped substring. The scan is ordinal case-insensitive and starts with
    /// <see cref="string.IndexOf(string, StringComparison)"/> on the fixed prefix, so ordinary log text without
    /// the prefix is a single native scan without allocation. Every occurrence in the value is replaced.
    /// </summary>
    /// <param name="value">The text that may contain machine-token-shaped substrings.</param>
    /// <returns>The original instance when no token shape occurs; otherwise a masked copy.</returns>
    public static string Mask(string value)
    {
        var index = value.IndexOf(Prefix, StringComparison.OrdinalIgnoreCase);
        if (index < 0)
        {
            return value;
        }

        StringBuilder? masked = null;
        var copiedThrough = 0;
        while (index >= 0)
        {
            if (IsTokenAt(value, index))
            {
                masked ??= new StringBuilder(value.Length);
                masked.Append(value, copiedThrough, index - copiedThrough);
                masked.Append(MaskedToken);
                copiedThrough = index + Prefix.Length + EncodedEntropyLength;
                index = value.IndexOf(Prefix, copiedThrough, StringComparison.OrdinalIgnoreCase);
            }
            else
            {
                index = value.IndexOf(Prefix, index + 1, StringComparison.OrdinalIgnoreCase);
            }
        }

        if (masked is null)
        {
            return value;
        }

        masked.Append(value, copiedThrough, value.Length - copiedThrough);
        return masked.ToString();
    }

    private static bool IsTokenAt(string value, int prefixIndex)
    {
        var encodedStart = prefixIndex + Prefix.Length;
        if (encodedStart + EncodedEntropyLength > value.Length)
        {
            return false;
        }

        for (var position = encodedStart; position < encodedStart + EncodedEntropyLength; position++)
        {
            if (!IsBase64UrlCharacter(value[position]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsBase64UrlCharacter(char character)
        => character is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '-' or '_';
}
