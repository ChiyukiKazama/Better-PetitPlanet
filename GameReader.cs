using System.Security.Cryptography;
using System.Runtime.InteropServices;

namespace BetterPetitPlanet;

internal static class GameBuild
{
    // CN 1.0.0 only. A version string alone is not sufficient.
    internal const int Fps = 0x1E01E60, Cameras = 0x1E11740, Objects = 0x1F3E8B0;
    internal const int GameObjectVtable = 0x1B04E50;
    internal const int CameraVtable = 0x1B07430, RectVtable = 0x1B38540, TransformVtable = 0x1B38638;
    internal static void Verify(string path)
    {
        if (!string.Equals(Path.GetFileName(path), "PetitPlanet.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("请选择 PetitPlanet.exe");
        string dir = Path.GetDirectoryName(path)!;
        Check("PetitPlanet.exe", "669C91599F252F4DD7A8373363DE3A63C832084BF17CFB029119EAEF3FA92F5D");
        Check("UnityPlayer.dll", "0FEAD3335C0F4041B8919B5432FE4D29805CB246E0546FC8E610F7158CCA0157");
        Check("GameAssembly.dll", "BC5D46F0529EE7047328DCDB46A279BFE8342990A185554D011EF3C2A8120487");

        void Check(string name, string expected)
        {
            using var s = File.OpenRead(Path.Combine(dir, name));
            if (Convert.ToHexString(SHA256.HashData(s)) != expected)
                throw new InvalidDataException($"暂不支持此版本的 {name}，未应用修改");
        }
    }
}

internal abstract class GameReader(nint unity) : IDisposable
{
    public readonly nint Unity = unity;
    internal static bool Valid(nint address) => address > 0x10000 && (long)address < 0x7FFFFFFF0000;
    public abstract bool ReadBytes(nint address, Span<byte> bytes);
    public abstract void Dispose();

    public bool Read<T>(nint address, out T value) where T : unmanaged
    {
        value = default;
        if (ReadBytes(address, MemoryMarshal.AsBytes(MemoryMarshal.CreateSpan(ref value, 1)))) return true;
        value = default;
        return false;
    }

    public T Get<T>(nint address) where T : unmanaged { Read(address, out T value); return value; }
    public nint Ptr(nint address) => Get<nint>(address);
}
