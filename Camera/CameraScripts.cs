using System.Text;
using System.Text.RegularExpressions;

namespace BetterPetitPlanet;

// CN 1.0.0. Only inspect MonoBehaviour script references on camera objects.
// The component holds a Unity instance ID, not a serialized asset path ID.
internal sealed class CameraScripts(GameReader d)
{
    internal const int Behaviour = 0x1B47D48, Script = 0x1B47A10, ScriptTable = 0x1F3E8A8;
    readonly Dictionary<int,string> _names = new();
    internal Action<Node,nint,nint,string,bool>? CameraComponent;

    internal static uint Key(int id)
    {
        unchecked
        {
            uint h = (uint)id * 0x1001 + 0x7ED55D16;
            h ^= (h >> 19) ^ 0xC761C23C;
            h = h * 33 + 0x165667B1;
            h = (h - 0x2C5D9B94) ^ (h << 9);
            h = h * 9 - 0x28FB93B;
            return h ^ (h >> 16) ^ 0xB55A4F09;
        }
    }

    nint ScriptObject(int id)
    {
        var table = d.Ptr(d.Unity + ScriptTable);
        if (!GameReader.Valid(table) || !d.Read(table+8, out uint mask) ||
            mask is < 8 or > 0x4000000 || (mask & 7)!=0) return 0;
        var slots = d.Ptr(table);
        if (!GameReader.Valid(slots)) return 0;
        uint key = Key(id), offset = key & mask;
        for (uint step=8; step<=8*32; step+=8)
        {
            nint slot = slots + (int)offset * 3;
            if (!d.Read(slot, out uint hash) || hash==uint.MaxValue) return 0;
            if (hash==(key & ~3u) && d.Get<int>(slot+8)==id)
            {
                nint obj = d.Ptr(slot+16);
                return GameReader.Valid(obj) && d.Ptr(obj)==d.Unity+Script &&
                    d.Get<int>(obj+8)==id && d.Ptr(table)==slots ? obj : 0;
            }
            offset=(offset+step)&mask;
        }
        return 0;
    }

    string Identifier(nint storage)
    {
        if (!d.Read(storage+32, out byte kind) || kind>1) return "";
        bool local = kind==1;
        nint address = local ? storage : d.Ptr(storage);
        if (!GameReader.Valid(address)) return "";
        Span<byte> buffer = stackalloc byte[96];
        var text = local ? buffer[..25] : buffer;
        if (!d.ReadBytes(address,text)) return "";
        int length = text.IndexOf((byte)0);
        if (length<=0) return "";
        string name = Encoding.ASCII.GetString(text[..length]);
        return Regex.IsMatch(name, @"^[A-Za-z_][A-Za-z0-9_.]*$") ? name : "";
    }

    string Class(int id)
    {
        if (id==0) return "no-script";
        if (_names.TryGetValue(id, out var name)) return name;
        nint script=ScriptObject(id);
        if (script==0) return "unresolved";
        name=Identifier(script+0x88);
        if (name.Length==0 || d.Get<int>(script+8)!=id) return "unnamed";
        string ns=Identifier(script+0xB0);
        if (ns.Length>0) name=ns+"."+name;
        if (_names.Count<128) _names[id]=name;
        return name;
    }

    public string Describe(Node host) => Describe(host, out _, out _);

    public string Describe(Node host, out int freeLooks, out bool brain)
    {
        freeLooks=0;
        brain=false;
        if (!host.Alive(d,false)) return "gone";
        var list=d.Ptr(host.Object+0x30);
        int count=d.Get<ushort>(host.Object+0x3C);
        if (!GameReader.Valid(list) || count is <1 or >64 || d.Ptr(list+8)!=host.Transform) return "pending";
        var scripts=new List<string>();
        for (int i=1;i<count;i++)
        {
            var component=d.Ptr(list+i*16+8);
            if (!GameReader.Valid(component) || d.Ptr(component+0x28)!=host.Object ||
                d.Ptr(component)!=d.Unity+Behaviour) continue;
            int id=d.Get<int>(component+0xE0);
            var name=Class(id);
            if (d.Get<int>(component+0xE0)!=id || d.Ptr(component+0x28)!=host.Object) return "pending";
            bool enabled=d.Get<byte>(component+0x30)==1;
            if (CameraComponent != null && name is ("Cinemachine.CinemachineFreeLook" or
                "Cinemachine.CinemachineVirtualCamera" or "Cinemachine.CinemachineOrbitalTransposer" or
                "Cinemachine.CinemachineBrain"))
                CameraComponent(host,component,ScriptObject(id),name,enabled);
            if (enabled && name=="Cinemachine.CinemachineFreeLook") freeLooks++;
            if (enabled && name=="Cinemachine.CinemachineBrain") brain=true;
            scripts.Add($"#{i} {name} {(enabled ? "on":"off")}");
        }
        if (d.Ptr(host.Object+0x30)!=list || !host.Alive(d,false)) return "pending";
        return scripts.Count==0 ? "no behaviours" : string.Join(" | ",scripts);
    }
}
