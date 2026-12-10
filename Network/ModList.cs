using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using CradleLoader.Loader;

namespace CradleNoels.Network;

// Summarizes the loaded mod packages, so a host and its guests can tell whether they run the same mods.
internal static class ModList
{
    private static string digest;

    /// <summary>Hash of every loaded package's id, version and file hash. Computed on first use.</summary>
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

    private static string Line(ModPackage package)
    {
        string hash = "";
        if (!package.IsFolder)
        {
            try
            {
                using var sha = SHA256.Create();
                using var stream = File.OpenRead(package.SourcePath);
                hash = Hex(sha.ComputeHash(stream));
            }
            catch (Exception e)
            {
                Plugin.Logger?.LogWarning($"Could not hash mod package {package.Id}: {e.Message}");
            }
        }
        return $"{package.Id}|{package.Version}|{hash}";
    }

    private static string Hex(byte[] bytes) => BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
}
