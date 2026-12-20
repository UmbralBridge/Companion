using UmbralBridge.AdapterSdk;

namespace UmbralBridge.Companion.PrivateAccess;

internal sealed record LocalAdapter(string File, Package Module, string Digest);

internal static class AdapterCatalog
{
    internal static string Folder => Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "UmbralBridge", "Adapters");

    internal static byte[] Read(string path, int limit)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException();
        using var stream = File.OpenRead(path);
        if (stream.Length > limit) throw new InvalidDataException();
        byte[] bytes = new byte[checked((int)stream.Length)];
        stream.ReadExactly(bytes);
        return bytes;
    }

    internal static LocalAdapter Load(string path)
    {
        Package module;
        if (Directory.Exists(path))
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException();
            module = new(Protocol.Decode<Manifest>(Read(Path.Combine(path, "manifest.json"), 8192)),
                Read(Path.Combine(path, "adapter.wasm"), Protocol.MaxModule));
        }
        else module = Protocol.Decode<Package>(Read(path, Protocol.MaxEnvelope));
        var digest = Protocol.Fingerprint(module);
        if (!module.Wasm.AsSpan().StartsWith(new byte[] {0,97,115,109,1,0,0,0}) ||
            module.Manifest.Id.Equals("org.umbralbridge.vlc", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException();
        return new(path, module, digest);
    }

    internal static List<LocalAdapter> Scan(string folder, out int errors)
    {
        errors = 0;
        List<LocalAdapter> result = [];
        try
        {
            Directory.CreateDirectory(folder);
            if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0) throw new IOException();
            foreach (var entry in Directory.EnumerateFileSystemEntries(folder))
            {
                if (!Directory.Exists(entry) && !entry.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) continue;
                if (result.Count + errors >= 64) { errors++; break; }
                try { result.Add(Load(entry)); }
                catch (Exception) { errors++; }
            }
        }
        catch (Exception) { errors++; }
        return result;
    }
}
