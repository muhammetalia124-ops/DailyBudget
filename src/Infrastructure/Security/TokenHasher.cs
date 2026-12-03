using System.Security.Cryptography;
using System.Text;

namespace DailyBudget.Infrastructure.Security;

public static class TokenHasher
{
    public static string Hash(string token, byte[] key)
    {
        using var hmac = new HMACSHA256(key);
        return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(token)));
    }

    public static bool Matches(string token, string expectedHash, byte[] key)
    {
        try
        {
            var actualBytes = Convert.FromHexString(Hash(token, key));
            var expectedBytes = Convert.FromHexString(expectedHash);
            return actualBytes.Length == expectedBytes.Length &&
                   CryptographicOperations.FixedTimeEquals(actualBytes, expectedBytes);
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
