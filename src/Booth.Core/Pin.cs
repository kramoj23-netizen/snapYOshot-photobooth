using System.Security.Cryptography;

namespace Booth.Core;

/// <summary>Operator PIN: 4-8 digits, stored as PBKDF2-SHA256 with a random salt.</summary>
public static class Pin
{
    private const int Iterations = 200_000;

    public static bool IsValidFormat(string pin) => pin.Length is >= 4 and <= 8 && pin.All(char.IsAsciiDigit);

    public static (string Hash, string Salt) Hash(string pin)
    {
        if (!IsValidFormat(pin)) throw new ArgumentException("A PIN is 4 to 8 digits.", nameof(pin));
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(pin, salt, Iterations, HashAlgorithmName.SHA256, 32);
        return (Convert.ToBase64String(hash), Convert.ToBase64String(salt));
    }

    public static bool Verify(string pin, string hash, string salt)
    {
        if (!IsValidFormat(pin)) return false;
        var expected = Convert.FromBase64String(hash);
        var actual = Rfc2898DeriveBytes.Pbkdf2(pin, Convert.FromBase64String(salt), Iterations, HashAlgorithmName.SHA256, expected.Length);
        return CryptographicOperations.FixedTimeEquals(expected, actual);
    }
}

/// <summary>5 wrong PINs in a row locks entry for 60 seconds.</summary>
public sealed class PinGate(TimeProvider? time = null)
{
    public const int MaxTries = 5;
    public static readonly TimeSpan Lockout = TimeSpan.FromSeconds(60);
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private int _wrong;
    private DateTimeOffset _lockedUntil = DateTimeOffset.MinValue;

    public TimeSpan LockedFor
    {
        get
        {
            var left = _lockedUntil - _time.GetUtcNow();
            return left > TimeSpan.Zero ? left : TimeSpan.Zero;
        }
    }

    /// <summary>Returns true when the PIN is right. While locked out, always false.</summary>
    public bool TryEnter(string pin, string? hash, string? salt)
    {
        if (LockedFor > TimeSpan.Zero) return false;
        if (hash == null || salt == null) return true; // no PIN set yet: the desk shows a warning
        if (Pin.Verify(pin, hash, salt)) { _wrong = 0; return true; }
        if (++_wrong >= MaxTries)
        {
            _wrong = 0;
            _lockedUntil = _time.GetUtcNow() + Lockout;
        }
        return false;
    }
}
