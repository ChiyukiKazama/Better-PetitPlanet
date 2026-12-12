namespace BetterPetitPlanet;

// Native behaviour, registered script and managed instance must still describe the
// same object. References are live only for this attachment and never persisted.
internal readonly record struct Part(Node Host, nint Native, int Id, nint Script, nint Instance, nint Type, nint Parent)
{
    public static Part Capture(GameReader d,Node host,nint native,nint script) =>
        new(host,native,d.Get<int>(native+8),script,d.Ptr(native+0x20),d.Ptr(d.Ptr(script+0x78)),d.Ptr(host.Transform+0x88));

    public bool Valid(GameReader d,bool active) =>
        Id!=0 && GameReader.Valid(Type) && GameReader.Valid(Instance) && Host.Alive(d,active) &&
        d.Ptr(Host.Transform+0x88)==Parent && d.Ptr(Native)==d.Unity+CameraScripts.Behaviour &&
        d.Get<int>(Native+8)==Id && d.Ptr(Native+0x28)==Host.Object &&
        (!active || d.Get<byte>(Native+0x30)==1) && d.Ptr(Script)==d.Unity+CameraScripts.Script &&
        d.Get<int>(Native+0xE0)==d.Get<int>(Script+8) && d.Ptr(d.Ptr(Script+0x78))==Type &&
        d.Ptr(d.Ptr(Native+0xE8))==Type && d.Ptr(Native+0x20)==Instance &&
        d.Ptr(Instance)==Type && d.Ptr(Instance+0x10)==Native;
}

internal sealed class RigSet(Part root, Part[] rigs, Part[] bodies)
{
    public Part Root => root;
    public Part[] Rigs => rigs;
    public Part[] Bodies => bodies;

    public static RigSet? Resolve(GameReader d, List<(Part Part,string Type)> active)
    {
        var roots=active.Where(x=>x.Type=="Cinemachine.CinemachineFreeLook").ToArray();
        if (roots.Length!=1) return null;
        var root=roots[0].Part;
        var idx=new SceneIndex(d);
        string Name(nint tr)=>Match.Token(idx.Name(d.Ptr(tr+0x28)));
        if (Name(root.Host.Transform)!="camfreelook" || Name(root.Parent)!="freelookroot" || !root.Valid(d,true)) return null;
        var rigs=active.Where(x=>x.Type=="Cinemachine.CinemachineVirtualCamera" && x.Part.Parent==root.Host.Transform)
            .Select(x=>x.Part).ToArray();
        if (rigs.Length!=3 || !rigs.Select(p=>Name(p.Host.Transform)).Order().SequenceEqual(new[]{"bottomrig","middlerig","toprig"}))
            return null;
        var bodies=active.Where(x=>x.Type=="Cinemachine.CinemachineOrbitalTransposer" &&
            rigs.Any(p=>x.Part.Parent==p.Host.Transform) && Name(x.Part.Host.Transform)=="cm").Select(x=>x.Part).ToArray();
        if (bodies.Length!=3 || bodies.Select(p=>p.Parent).Distinct().Count()!=3) return null;
        return new(root,rigs,bodies);
    }
}
