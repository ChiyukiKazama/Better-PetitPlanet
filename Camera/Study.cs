using System.Numerics;

namespace BetterPetitPlanet;

internal sealed class Study
{
    readonly GameReader d;
    readonly SceneIndex index;
    internal SceneIndex Index => index;
    readonly CameraScripts scripts;
    readonly Dictionary<Node,string> hosts = new();
    readonly Dictionary<Node,string> reports = new();
    readonly Dictionary<Node,int> numbers = new();
    readonly FollowWindow window = new();
    int nextNumber;
    string? lastPhase;
    readonly Action<string> log;
    Node avatar, primary;
    internal Node Primary => primary;
    internal float VerticalFov { get; private set; }
    internal float? AvatarDistance { get; private set; }
    internal bool CanFollow { get; private set; }
    internal string Context => mode ?? "waiting";
    internal bool Settled => lastPhase?.StartsWith("candidate ")==true;
    string? mode;
    (int Fov, int Distance)? last;
    internal Action<Node,nint,nint,string,bool>? CameraComponent
    {
        set => scripts.CameraComponent=value;
    }
    public Study(GameReader data, Action<string> output, bool includeHud=false, bool logHud=false)
    {
        d=data;
        log=output;
        scripts=new(data);
        index=new(data,logHud:logHud,onWorldNode:Observe, includeHud:includeHud);
    }

    void Observe(Node node,string name)
    {
        if (name=="goodavatar" && index.PathOf(node)=="/gamesceneroot/goodavatar") avatar=node;
        if (hosts.Count>=48 || name.Length==0 || name.Length>72) return;
        if (name is "cameraroot" or "maincamera" or "cm" or "toprig" or "middlerig" or "bottomrig" or "top" or "middle" or "bottom" ||
            name.Contains("vcam") ||
            name.Contains("freelook") || name.Contains("cinemachine") || name.StartsWith("hygcamera") ||
            name.EndsWith("camera") && !name.Contains("reflection") && !name.StartsWith("ui"))
            hosts[node]=name;
    }

    // Report a distance only when world positions can be compared. Never
    // alter camera pose, and never log avatar position or identifiers.
    float? Distance(Node main)
    {
        if (!avatar.Alive(d) || d.Ptr(main.Transform+0x88)!=0) return null;
        var root=index.Identify(d.Ptr(d.Ptr(avatar.Transform+0x88)+0x28));
        if (!root.Alive(d) || root.Transform!=d.Ptr(avatar.Transform+0x88) ||
            d.Ptr(root.Transform+0x88)!=0 || index.PathOf(root)!="/gamesceneroot") return null;
        var m=main.Trs(d);
        var a=avatar.Trs(d);
        var r=root.Trs(d);
        if (m==0 || a==0 || r==0 || !d.Read(m,out Vector3 eye) || !d.Read(a,out Vector3 point) ||
            !d.Read(r,out Vector3 origin) || !d.Read(r+16,out Quaternion q) ||
            !d.Read(r+32,out Vector3 scale) || Math.Abs(q.LengthSquared()-1)>.01f) return null;
        float distance=Vector3.Distance(eye,origin+Vector3.Transform(scale*point,q));
        return distance is >0 and <200 ? distance : null;
    }

    (Node Node, float Fov) Main()
    {
        var list=d.Ptr(d.Unity+GameBuild.Cameras);
        int count=d.Get<int>(list+16);
        var entries=d.Ptr(list);
        if (!GameReader.Valid(entries) || count is <1 or >256) return default;
        for (int i=count-1;i>=0;i--)
        {
            nint cam=d.Ptr(entries+i*8);
            if (d.Ptr(cam)!=d.Unity+GameBuild.CameraVtable) continue;
            var n=index.Identify(d.Ptr(cam+0x28));
            if (!n.Alive(d) || d.Get<ushort>(n.Object+0x44)!=5 || d.Get<byte>(cam+0x30)!=1) continue;
            if (d.Read(cam+0x188,out float fov) && fov is >0 and <180 && d.Ptr(cam+0x28)==n.Object)
                return (n,fov);
        }
        return default;
    }

    public void Sample(bool refresh=true, bool keepActive=false, long? now=null)
    {
        if (refresh) index.Refresh();
        var (node,fov)=Main();
        string current=index.BlockingPage?.Split('/').Last() ??
            (!index.Ready && !keepActive ? "indexing" : index.Active.Any(p=>p.Role==Role.Hud) ? "main-hud" : "no-hud");
        if (current!=mode || primary!=node)
        {
            mode=current;
            primary=node;
            last=null;
            log($"context {mode} main={(node==default ? "none":"active")}");
        }
        if (node!=default) hosts[node]="maincamera";
        int activeCount=0, rigNumber=0;
        bool brain=false;
        foreach (var (host,name) in hosts)
        {
            if (!host.Alive(d,false))
            {
                hosts.Remove(host);
                reports.Remove(host);
                numbers.Remove(host);
                continue;
            }
            if (!numbers.TryGetValue(host,out int number)) numbers[host]=number=++nextNumber;
            int freeLooks=0;
            bool hasBrain=false;
            string state=host.Alive(d) ? scripts.Describe(host,out freeLooks,out hasBrain) : "inactive";
            if (host==node && hasBrain && state!="pending") brain=true;
            if (freeLooks>0)
            {
                activeCount+=freeLooks;
                if (name=="camfreelook" && state!="pending") rigNumber=number;
            }
            if (reports.GetValueOrDefault(host)==state) continue;
            reports[host]=state;
            log($"host {name}@{number} {state}");
        }
        var dist=node==default ? null : Distance(node);
        VerticalFov=fov;
        AvatarDistance=dist;
        CanFollow=current=="main-hud" && brain && activeCount==1 && rigNumber!=0 &&
            dist.HasValue && node!=default;
        string phase=window.Observe(now ?? Environment.TickCount64,current,node,brain,activeCount,rigNumber,fov,dist);
        if (phase!=lastPhase)
        {
            log($"follow {phase}");
            lastPhase=phase;
        }
        if (node==default || !refresh) return;
        var values=((int)MathF.Round(fov*10),(int)MathF.Round((dist??-1)*10));
        if (last==values) return;
        last=values;
        log($"lens {mode} verticalFov={fov:F2} avatarDistance={dist?.ToString("F2")??"unknown"}");
    }
}

// Diagnostic labels only. Seeing a FreeLook component enabled does not prove
// that the Brain has selected it or completed its last blend.
internal sealed class FollowWindow
{
    Node previous;
    int previousRig;
    float baseline;
    long since;

    public string Observe(long now,string context,Node camera,bool brain,int enabled,int rig,float fov,float? distance)
    {
        if (context!="main-hud" || camera==default || !brain || enabled!=1 || rig==0 ||
            distance is not (>0 and <200) || fov is not (>0 and <180))
        {
            previous=default;
            return "excluded";
        }
        if (camera!=previous || rig!=previousRig || Math.Abs(fov-baseline)>.2f)
        {
            previous=camera;
            previousRig=rig;
            baseline=fov;
            since=now;
        }
        return now-since<1000 ? "settling" : $"candidate camfreelook@{rig}";
    }
}
