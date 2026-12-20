#if UMBRAL_ADAPTERS
using UmbralBridge.AdapterSdk;
using UmbralBridge.Companion.PrivateAccess;

namespace UmbralBridge.Companion.Tests;

public class AdapterCatalogTests
{
    [Fact]
    public void CopiedModulesAreListedWithoutExecution()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var part = folder.CreateSubdirectory("community");
            byte[] bytes = [0,97,115,109,1,0,0,0];
            var manifest = new Manifest(1,"player.test","1",["observe"]);
            File.WriteAllBytes(Path.Combine(part.FullName,"manifest.json"),Protocol.Encode(manifest));
            File.WriteAllBytes(Path.Combine(part.FullName,"adapter.wasm"),bytes);
            var original = Assert.Single(AdapterCatalog.Scan(folder.FullName,out var errors));
            Assert.Equal(0,errors);
            File.WriteAllBytes(Path.Combine(part.FullName,"manifest.json"),Protocol.Encode(manifest with {Version="2"}));
            Assert.NotEqual(original.Digest,Assert.Single(AdapterCatalog.Scan(folder.FullName,out _)).Digest);
            var json = Path.Combine(folder.FullName,"adapter.json");
            File.WriteAllBytes(json,Protocol.Encode(new Package(manifest,bytes)));
            Assert.Equal(2,AdapterCatalog.Scan(folder.FullName,out _).Count);
            File.WriteAllBytes(json,Protocol.Encode(new Package(manifest with {Id="org.umbralbridge.vlc"},bytes)));
            Assert.Single(AdapterCatalog.Scan(folder.FullName,out errors));
            Assert.Equal(1,errors);
        }
        finally { folder.Delete(true); }
    }
}
#endif
