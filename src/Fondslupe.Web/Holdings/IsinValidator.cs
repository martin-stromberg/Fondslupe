namespace Fondslupe.Web.Holdings;

/// <summary>Validates the syntactic form and check digit of International Securities Identification Numbers.</summary>
public static class IsinValidator
{
    /// <summary>
    /// Normalizes an ISIN to uppercase storage form when it has the required twelve-character
    /// shape and a valid Luhn check digit.
    /// </summary>
    /// <param name="value">The user-supplied route value.</param>
    /// <param name="normalizedIsin">The canonical uppercase ISIN when valid; otherwise empty.</param>
    /// <returns><c>true</c> only for a syntactically valid ISIN.</returns>
    public static bool TryNormalize(string? value, out string normalizedIsin)
    {
        normalizedIsin = string.Empty;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var candidate = value.ToUpperInvariant();
        if (candidate.Length != 12 || !HasValidShape(candidate) || !HasValidCheckDigit(candidate))
        {
            return false;
        }

        normalizedIsin = candidate;
        return true;
    }

    /// <summary>
    /// Strictly validates an ISIN exactly as delivered: twelve characters, uppercase shape and
    /// valid Luhn check digit, without any case or whitespace normalization. A checksum failure
    /// means corrupted data rather than a no-longer-valid real security, because the ISIN check
    /// digit is fixed at issuance and does not expire with the instrument.
    /// </summary>
    public static bool IsValidAsDelivered(string value)
        => value.Length == 12 && HasValidShape(value) && HasValidCheckDigit(value);

    private static bool HasValidShape(string candidate)
    {
        for (var index = 0; index < candidate.Length; index++)
        {
            var character = candidate[index];
            var valid = index switch
            {
                0 or 1 => character is >= 'A' and <= 'Z',
                11 => character is >= '0' and <= '9',
                _ => character is >= 'A' and <= 'Z' or >= '0' and <= '9',
            };
            if (!valid)
            {
                return false;
            }
        }

        return true;
    }

    private static bool HasValidCheckDigit(string candidate)
    {
        // ISIN first expands letters to their numeric values (A=10 ... Z=35). The resulting
        // variable-length digit string is then validated as an ordinary Luhn number: walking
        // from the right, every second digit (starting with the digit left of the check digit)
        // is doubled. Because the expansion length depends on the letters, the starting parity
        // must not be derived from the expanded length.
        var sum = 0;
        var indexFromRight = 0;
        for (var sourceIndex = candidate.Length - 1; sourceIndex >= 0; sourceIndex--)
        {
            var character = candidate[sourceIndex];
            if (character is >= '0' and <= '9')
            {
                sum += LuhnValue(character - '0', ref indexFromRight);
                continue;
            }

            var letterValue = character - 'A' + 10;
            foreach (var digitCharacter in letterValue.ToString(System.Globalization.CultureInfo.InvariantCulture).Reverse())
            {
                sum += LuhnValue(digitCharacter - '0', ref indexFromRight);
            }
        }

        return sum % 10 == 0;

        static int LuhnValue(int digit, ref int positionFromRight)
        {
            var result = digit;
            if (positionFromRight % 2 == 1)
            {
                result *= 2;
                if (result > 9)
                {
                    result -= 9;
                }
            }

            positionFromRight++;
            return result;
        }
    }
}
