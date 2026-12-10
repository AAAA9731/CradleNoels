using System;
using System.Collections.Generic;
using System.IO;
using CradleLoader;

namespace CradleNoels.Battle;

/// <summary>The host's simulator files, kept between matches: an int count, then per file an int length and the bytes.</summary>
internal static class SimStore
{
    private static string FilePath => Path.Combine(CLAPI.Paths.ConfigDir, "CradleNoels", "simulator.dat");

    internal static List<byte[]> Load()
    {
        var files = new List<byte[]>();
        try
        {
            if (!File.Exists(FilePath)) return files;
            using var reader = new BinaryReader(File.OpenRead(FilePath));
            int count = reader.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                int length = reader.ReadInt32();
                if (length < 0 || length > reader.BaseStream.Length - reader.BaseStream.Position) throw new InvalidDataException("bad length " + length);
                byte[] bytes = reader.ReadBytes(length);
                if (bytes.Length != length) throw new InvalidDataException("short read");
                files.Add(bytes);
            }
        }
        catch (Exception ex)
        {
            Plugin.Logger.LogWarning("Reading the simulator files: " + ex.Message);
            files.Clear();
        }
        return files;
    }

    internal static void Save(List<byte[]> files)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            using var writer = new BinaryWriter(File.Create(FilePath));
            writer.Write(files.Count);
            foreach (var bytes in files)
            {
                writer.Write(bytes.Length);
                writer.Write(bytes);
            }
        }
        catch (Exception ex)
        {
            Plugin.Logger.LogWarning("Saving the simulator files: " + ex.Message);
        }
    }
}
