using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace AOOfflineServer.Core.Crypto;

/// <summary>
/// Exact port of Atelier Online JP v3.15.3 FileManager encryption/decryption.
/// Verified against FileManager..cctor, FileManager.GenerateKeyFromPassword,
/// FileManager.DecryptBytes, and FileManager.LoadFromBytes in libil2cpp.so &amp; exportAOJP.c:
///   - PBKDF2-HMAC-SHA1 (Rfc2898DeriveBytes), 327 iterations (0x147)
///   - Salt: "jIH1XFsFaxbiIe1a" (UTF-8)
///   - Default Password: "EO87fRAJE7F2DVlv"
///   - AES-256-CBC (RijndaelManaged default KeySize=256, BlockSize=128, PKCS7)
///   - Inner payload: GZip-compressed UTF-8 JSON (Ionic.Zlib.GZipStream)
/// </summary>
public static class AoFileCrypto
{
    public const string DefaultSalt = "jIH1XFsFaxbiIe1a";
    public const string DefaultEncryptKey = "EO87fRAJE7F2DVlv";
    public const int Iterations = 327; // 0x147

    private static (byte[] Key, byte[] Iv) DeriveKeyAndIv(string? password = null)
    {
        var pw = string.IsNullOrEmpty(password) ? DefaultEncryptKey : password;
        var saltBytes = Encoding.UTF8.GetBytes(DefaultSalt);
#pragma warning disable SYSLIB0041 // Match OG .NET Rfc2898DeriveBytes SHA1 sequential GetBytes(32) + GetBytes(16)
        using var kdf = new Rfc2898DeriveBytes(pw, saltBytes, Iterations);
#pragma warning restore SYSLIB0041
        var key = kdf.GetBytes(32);
        var iv = kdf.GetBytes(16);
        return (key, iv);
    }

    public static byte[] DecryptToRawBytes(byte[] encryptedBytes, string? password = null)
    {
        var (key, iv) = DeriveKeyAndIv(password);
        using var aes = Aes.Create();
        aes.KeySize = 256;
        aes.BlockSize = 128;
        aes.Mode = CipherMode.CBC;
        aes.Padding = PaddingMode.PKCS7;
        aes.Key = key;
        aes.IV = iv;

        using var dec = aes.CreateDecryptor();
        var gzBytes = dec.TransformFinalBlock(encryptedBytes, 0, encryptedBytes.Length);

        using var input = new MemoryStream(gzBytes);
        using var gz = new GZipStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        gz.CopyTo(output);
        return output.ToArray();
    }

    public static string DecryptFileToString(string filePath, string? password = null)
    {
        var enc = File.ReadAllBytes(filePath);
        return Encoding.UTF8.GetString(DecryptToRawBytes(enc, password));
    }

    public static byte[] EncryptString(string content, string? password = null)
    {
        var utf8 = Encoding.UTF8.GetBytes(content);
        byte[] gzBytes;
        using (var ms = new MemoryStream())
        {
            using (var gz = new GZipStream(ms, CompressionLevel.Optimal, leaveOpen: true))
            {
                gz.Write(utf8, 0, utf8.Length);
            }
            gzBytes = ms.ToArray();
        }

        var (key, iv) = DeriveKeyAndIv(password);
        using var aes = Aes.Create();
        aes.KeySize = 256;
        aes.BlockSize = 128;
        aes.Mode = CipherMode.CBC;
        aes.Padding = PaddingMode.PKCS7;
        aes.Key = key;
        aes.IV = iv;

        using var enc = aes.CreateEncryptor();
        return enc.TransformFinalBlock(gzBytes, 0, gzBytes.Length);
    }

    public static string Md5Hex(string text) =>
        Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
}
