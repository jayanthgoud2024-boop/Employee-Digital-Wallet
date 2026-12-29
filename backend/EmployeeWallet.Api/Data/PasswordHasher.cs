using System.Security.Cryptography;
using System.Text;

namespace EmployeeWallet.Api.Data;

public static class PasswordHasher
{
    private const int Iterations = 100_000;
    private const int KeySize = 32;

    public static string HashPassword(string password, string saltBase64)
    {
        var salt = Convert.FromBase64String(saltBase64);
        var hash = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(password),
            salt,
            Iterations,
            HashAlgorithmName.SHA256,
            KeySize);
        return Convert.ToBase64String(hash);
    }

    public static string CreateSalt()
    {
        return Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
    }

    public static bool VerifyPassword(string password, string saltBase64, string expectedHashBase64)
    {
        var computed = HashPassword(password, saltBase64);
        var computedBytes = Convert.FromBase64String(computed);
        var expectedBytes = Convert.FromBase64String(expectedHashBase64);
        return CryptographicOperations.FixedTimeEquals(computedBytes, expectedBytes);
    }
}
