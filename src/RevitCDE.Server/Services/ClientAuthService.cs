using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace RevitCDE.Server.Services
{
    public class ClientTokenPayload
    {
        public string ProjectId { get; set; } = string.Empty;
        public string ViewerName { get; set; } = "Cliente";
        public long ExpiresUnix { get; set; }
    }

    /// <summary>
    /// Servicio de autenticación segura por proyecto para el Portal Cliente.
    /// Utiliza PBKDF2-SHA256 para contraseñas y tokens HMAC-SHA256 ligados exclusivamente a un ProjectId.
    /// </summary>
    public class ClientAuthService
    {
        private readonly byte[] _signingKey;

        public ClientAuthService(IConfiguration config)
        {
            string root = config["CdeStorage:RootPath"] ?? "cde_storage";
            string absRoot = Path.IsPathRooted(root) ? root : Path.Combine(AppContext.BaseDirectory, root);
            Directory.CreateDirectory(absRoot);

            string secretPath = Path.Combine(absRoot, ".client_portal_secret");
            if (File.Exists(secretPath))
            {
                _signingKey = Convert.FromBase64String(File.ReadAllText(secretPath).Trim());
            }
            else
            {
                _signingKey = RandomNumberGenerator.GetBytes(32);
                File.WriteAllText(secretPath, Convert.ToBase64String(_signingKey));
            }
        }

        public (string hash, string salt) HashPassword(string plainPassword)
        {
            byte[] saltBytes = RandomNumberGenerator.GetBytes(16);
            byte[] hashBytes = Rfc2898DeriveBytes.Pbkdf2(
                plainPassword,
                saltBytes,
                100_000,
                HashAlgorithmName.SHA256,
                32);

            return (Convert.ToBase64String(hashBytes), Convert.ToBase64String(saltBytes));
        }

        public bool VerifyPassword(string plainPassword, string storedHash, string storedSalt)
        {
            if (string.IsNullOrEmpty(storedHash) || string.IsNullOrEmpty(storedSalt))
                return true; // Sin contraseña configurada

            if (string.IsNullOrEmpty(plainPassword))
                return false;

            try
            {
                byte[] saltBytes = Convert.FromBase64String(storedSalt);
                byte[] expectedHash = Convert.FromBase64String(storedHash);
                byte[] actualHash = Rfc2898DeriveBytes.Pbkdf2(
                    plainPassword,
                    saltBytes,
                    100_000,
                    HashAlgorithmName.SHA256,
                    32);

                return CryptographicOperations.FixedTimeEquals(expectedHash, actualHash);
            }
            catch
            {
                return false;
            }
        }

        public (string token, DateTime expiresAtUtc) IssueToken(string projectId, string viewerName, TimeSpan? lifetime = null)
        {
            var expires = DateTime.UtcNow.Add(lifetime ?? TimeSpan.FromHours(24));
            var payload = new ClientTokenPayload
            {
                ProjectId = projectId,
                ViewerName = string.IsNullOrWhiteSpace(viewerName) ? "Cliente" : viewerName.Trim(),
                ExpiresUnix = new DateTimeOffset(expires).ToUnixTimeSeconds()
            };

            string payloadJson = JsonSerializer.Serialize(payload);
            string payloadB64 = Base64UrlEncode(Encoding.UTF8.GetBytes(payloadJson));
            string sigB64 = ComputeSignature(payloadB64);

            return ($"{payloadB64}.{sigB64}", expires);
        }

        public bool TryValidateToken(string? token, string expectedProjectId, out ClientTokenPayload? payload)
        {
            payload = null;
            if (string.IsNullOrWhiteSpace(token)) return false;

            var parts = token.Split('.');
            if (parts.Length != 2) return false;

            string expectedSig = ComputeSignature(parts[0]);
            if (!CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(expectedSig),
                Encoding.UTF8.GetBytes(parts[1])))
            {
                return false;
            }

            try
            {
                byte[] jsonBytes = Base64UrlDecode(parts[0]);
                var decoded = JsonSerializer.Deserialize<ClientTokenPayload>(Encoding.UTF8.GetString(jsonBytes));
                if (decoded == null) return false;
                if (!string.Equals(decoded.ProjectId, expectedProjectId, StringComparison.Ordinal))
                    return false;

                long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                if (decoded.ExpiresUnix < nowUnix) return false;

                payload = decoded;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private string ComputeSignature(string data)
        {
            using var hmac = new HMACSHA256(_signingKey);
            byte[] sig = hmac.ComputeHash(Encoding.UTF8.GetBytes(data));
            return Base64UrlEncode(sig);
        }

        private static string Base64UrlEncode(byte[] bytes) =>
            Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        private static byte[] Base64UrlDecode(string input)
        {
            string s = input.Replace('-', '+').Replace('_', '/');
            switch (s.Length % 4)
            {
                case 2: s += "=="; break;
                case 3: s += "="; break;
            }
            return Convert.FromBase64String(s);
        }
    }
}
