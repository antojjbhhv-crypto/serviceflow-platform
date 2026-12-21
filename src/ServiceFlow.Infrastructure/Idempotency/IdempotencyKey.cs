using System.Security.Cryptography;
using System.Text;

namespace ServiceFlow.Infrastructure.Idempotency;

public static class IdempotencyKey
{
    public const int MinimumLength = 16;

    public const int MaximumLength = 128;

    public static byte[] ComputeHash(string? rawValues)
    {
        if (rawValues is null)
        {
            throw G5Exception.KeyRequired();
        }

        var value = rawValues.Trim(' ', '\t');

        if (value.Length is < MinimumLength or > MaximumLength)
        {
            throw G5Exception.KeyInvalid(
                $"The Idempotency-Key must contain between {MinimumLength} and {MaximumLength} visible ASCII characters.");
        }

        if (!IsValidKeyCharacterSequence(value))
        {
            throw G5Exception.KeyInvalid(
                "The Idempotency-Key may contain only visible ASCII characters except comma.");
        }

        return SHA256.HashData(Encoding.UTF8.GetBytes(value));
    }

    /// <summary>
    /// Shared key format rule: 16..128 visible ASCII characters, comma excluded.
    /// Used by the G5 Idempotency-Key and by the S5.3 RepairTask-Key header.
    /// </summary>
    public static bool IsValidKeyCharacterSequence(string value)
    {
        if (value.Length is < MinimumLength or > MaximumLength)
        {
            return false;
        }

        foreach (var character in value)
        {
            if (character is >= (char)0x21 and <= (char)0x2B ||
                character is >= (char)0x2D and <= (char)0x7E)
            {
                continue;
            }

            return false;
        }

        return true;
    }
}
