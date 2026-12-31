using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;

namespace Fondslupe.Web.Security;

/// <summary>Creates and verifies opaque machine-client tokens. Plaintext tokens never leave this service except as one-time issuance results.</summary>
public static class ClientTokenService
{
    /// <summary>Number of cryptographic random bytes behind every issued token (256 bits).</summary>
    public const int TokenEntropyBytes = 32;

    private const string TokenPrefix = "flup_";

    /// <summary>Generates a new opaque token with 256 bits of cryptographic entropy.</summary>
    /// <returns>The one-time plaintext token.</returns>
    public static string GenerateToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(TokenEntropyBytes);
        return TokenPrefix + Base64UrlTextEncoder.Encode(bytes);
    }

    /// <summary>Computes the lowercase hexadecimal SHA-256 storage hash of a plaintext token.</summary>
    /// <param name="token">The plaintext token to hash.</param>
    /// <returns>The lowercase hexadecimal SHA-256 hash.</returns>
    public static string HashToken(string token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();
    }

    /// <summary>Compares two hexadecimal token hashes in constant time.</summary>
    /// <param name="leftHex">The first lowercase or uppercase hexadecimal hash.</param>
    /// <param name="rightHex">The second lowercase or uppercase hexadecimal hash.</param>
    /// <returns><c>true</c> when both hashes are byte-identical; otherwise <c>false</c>.</returns>
    public static bool FixedTimeEqualsHex(string leftHex, string rightHex)
    {
        if (!TryConvertHex(leftHex, out var left) || !TryConvertHex(rightHex, out var right))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(left, right);
    }

    private static bool TryConvertHex(string hex, out byte[] bytes)
    {
        bytes = [];
        if (hex.Length != 64 || hex.Length % 2 != 0)
        {
            return false;
        }

        try
        {
            bytes = Convert.FromHexString(hex);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
