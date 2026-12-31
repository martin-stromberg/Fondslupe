using System.Net;

namespace Fondslupe.Web.Security;

/// <summary>Validates and evaluates exact-IP and CIDR rules for machine clients.</summary>
public static class ClientIpRuleMatcher
{
    /// <summary>Validates an exact-IP or CIDR rule.</summary>
    /// <param name="rule">The rule to validate.</param>
    /// <returns><c>true</c> when the rule is syntactically valid; otherwise <c>false</c>.</returns>
    public static bool IsValidRule(string rule) => TryParseRule(rule, out _, out _);

    /// <summary>Determines whether any of the supplied rules matches the remote IP.</summary>
    /// <param name="rules">Exact-IP or CIDR rules. An empty list means unrestricted.</param>
    /// <param name="remoteIp">The observed immediate remote IP.</param>
    /// <returns><c>true</c> when unrestricted or at least one rule matches; otherwise <c>false</c>.</returns>
    public static bool IsAllowed(IReadOnlyList<string> rules, IPAddress? remoteIp)
    {
        if (rules.Count == 0)
        {
            return true;
        }

        if (remoteIp is null)
        {
            return false;
        }

        var normalizedRemote = Normalize(remoteIp);
        foreach (var rule in rules)
        {
            if (!TryParseRule(rule, out var network, out var prefixLength))
            {
                continue;
            }

            if (Matches(network, prefixLength, normalizedRemote))
            {
                return true;
            }
        }

        return false;
    }

    private static bool Matches(IPAddress network, int prefixLength, IPAddress remote)
    {
        var normalizedNetwork = Normalize(network);
        if (normalizedNetwork.AddressFamily != remote.AddressFamily)
        {
            return false;
        }

        var networkBytes = normalizedNetwork.GetAddressBytes();
        var remoteBytes = remote.GetAddressBytes();
        if (networkBytes.Length != remoteBytes.Length || prefixLength > networkBytes.Length * 8)
        {
            return false;
        }

        var wholeBytes = prefixLength / 8;
        for (var index = 0; index < wholeBytes; index++)
        {
            if (networkBytes[index] != remoteBytes[index])
            {
                return false;
            }
        }

        var remainingBits = prefixLength % 8;
        if (remainingBits == 0)
        {
            return true;
        }

        var mask = (byte)(0xFF << (8 - remainingBits));
        return (networkBytes[wholeBytes] & mask) == (remoteBytes[wholeBytes] & mask);
    }

    private static bool TryParseRule(string rule, out IPAddress network, out int prefixLength)
    {
        network = IPAddress.None;
        prefixLength = 0;
        if (string.IsNullOrWhiteSpace(rule))
        {
            return false;
        }

        var parts = rule.Trim().Split('/', StringSplitOptions.TrimEntries);
        if (parts.Length is < 1 or > 2 || !IPAddress.TryParse(parts[0], out var parsed))
        {
            return false;
        }

        var normalized = Normalize(parsed);
        network = normalized;
        var bitLength = normalized.GetAddressBytes().Length * 8;
        if (parts.Length == 1)
        {
            prefixLength = bitLength;
            return true;
        }

        return int.TryParse(parts[1], out prefixLength) && prefixLength >= 0 && prefixLength <= bitLength;
    }

    private static IPAddress Normalize(IPAddress address)
    {
        return address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
    }
}
