using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using CradleLoader.Loader;

namespace CradleNoels.Network;

internal static class ModList
{
    private static string digest;

    /// <summary>Hash of every loaded package's ID, version and install fingerprint, computed on first use.</summary>
    internal static string Digest => digest ??= Compute();

    private static string Compute()
    {
        var lines = CradleLoader.CLAPI.Modules.Packages
            .Where(p => p.State == ModPackageState.Loaded)
            .OrderBy(p => p.Id, StringComparer.Ordinal)
            .Select(Line)
            .ToList();
        foreach (var line in lines) Plugin.Logger?.LogInfo("Mod list: " + line);
        using var sha = SHA256.Create();
        return Hex(sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n", lines))));
    }

    private static string Line(ModPackage package) =>
        $"{package.Id}|{package.Version}|{package.InstallFingerprint}";

    private static string Hex(byte[] bytes) => BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
}
