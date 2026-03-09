using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace VpnWatchdog.Shared;

/// <summary>
/// VPN 凭据存储（DPAPI 机器级加密）
/// VPN credential store (DPAPI, machine scope)
/// 
/// 目的：让 LocalSystem 的 Windows Service 在“未登录”时也能自动 rasdial 连接。
/// Goal: Allow LocalSystem service to rasdial connect even before user logon.
/// </summary>
public static class CredentialStore
{
    public static string SecretsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "VpnWatchdog",
        "secrets.json");

    public sealed class VpnSecrets
    {
        public string VpnEntryName { get; set; } = "01.lynx";
        public string Username { get; set; } = "";

        /// <summary>
        /// Base64(DPAPI(LocalMachine) encrypted UTF8 password)
        /// </summary>
        public string PasswordProtectedBase64 { get; set; } = "";
    }

    public static bool TryLoad(out VpnSecrets secrets)
    {
        secrets = new VpnSecrets();
        try
        {
            if (!File.Exists(SecretsPath)) return false;
            var json = File.ReadAllText(SecretsPath, Encoding.UTF8);
            secrets = JsonSerializer.Deserialize<VpnSecrets>(json) ?? new VpnSecrets();
            return !string.IsNullOrWhiteSpace(secrets.Username) && !string.IsNullOrWhiteSpace(secrets.PasswordProtectedBase64);
        }
        catch
        {
            return false;
        }
    }

    public static void Save(string vpnEntryName, string username, string password)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SecretsPath) ?? throw new InvalidOperationException());

        var protectedBytes = ProtectedData.Protect(
            Encoding.UTF8.GetBytes(password),
            optionalEntropy: null,
            scope: DataProtectionScope.LocalMachine);

        var secrets = new VpnSecrets
        {
            VpnEntryName = vpnEntryName,
            Username = username,
            PasswordProtectedBase64 = Convert.ToBase64String(protectedBytes)
        };

        var json = JsonSerializer.Serialize(secrets, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(SecretsPath, json, Encoding.UTF8);
    }

    public static bool TryGetPassword(VpnSecrets secrets, out string password)
    {
        password = "";
        try
        {
            var bytes = Convert.FromBase64String(secrets.PasswordProtectedBase64);
            var plainBytes = ProtectedData.Unprotect(bytes, null, DataProtectionScope.LocalMachine);
            password = Encoding.UTF8.GetString(plainBytes);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
