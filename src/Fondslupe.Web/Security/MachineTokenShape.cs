namespace Fondslupe.Web.Security;

/// <summary>Detects the exact shape of machine tokens issued by the client-token service.</summary>
internal static class MachineTokenShape
{
    /// <summary>Returns true when the value contains a complete machine-token-shaped substring.</summary>
    /// <param name="value">The attacker-controlled or otherwise sensitive string to inspect.</param>
    /// <returns>True when a complete machine-token-shaped substring is present; otherwise false.</returns>
    public static bool Contains(string value)
    {
        const string prefix = "flup_";
        const int encodedEntropyLength = 43;
        var index = value.IndexOf(prefix, StringComparison.Ordinal);
        while (index >= 0)
        {
            var encodedStart = index + prefix.Length;
            if (encodedStart + encodedEntropyLength <= value.Length
                && value.Skip(encodedStart).Take(encodedEntropyLength).All(IsBase64UrlCharacter))
            {
                return true;
            }

            index = value.IndexOf(prefix, index + 1, StringComparison.Ordinal);
        }

        return false;

        static bool IsBase64UrlCharacter(char character)
            => character is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '-' or '_';
    }
}
