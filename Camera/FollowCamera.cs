using System.Numerics;

namespace BetterPetitPlanet;

// FreeLook's shared vertical FOV and three (height, radius) pairs.
// Keep the original values for the entire edit, including slider changes.
internal sealed class FollowCamera
{
    readonly GameData data;
    readonly Study study;
    readonly List<(Part Part, string Type)> parts = new();
    CameraValues? current;
    (int? Fov, int Percent)? stopped;
    long indexSince;

    public FollowCamera(GameData data)
    {
        this.data = data;
        study = new(data, _ => {}, includeHud: true, logHud: data is LiveGameData);
        study.CameraComponent = (host, component, script, name, enabled) =>
        {
            if (enabled && script != 0) parts.Add((Part.Capture(data, host, component, script), name));
        };
    }

    public SceneIndex Index => study.Index;

    public void Restore()
    {
        current?.Restore();
        current = null;
        stopped = null;
    }

    // Scene refreshes the shared HUD and camera index once per sample.
    public string Update(Settings settings)
    {
        int? fov = settings.ChangeFov ? settings.Fov : null;
        int percent = settings.ChangeDistance ? settings.Distance : 100;
        if (fov == null && percent == 100)
        {
            Restore();
            return "原始镜头";
        }

        parts.Clear();
        long now = Environment.TickCount64;
        if (Index.Ready) indexSince = 0;
        else if (indexSince == 0) indexSince = now;
        // A short index rebuild alone need not interrupt the same live rig.
        // Blocking pages, lost HUD, and changed camera identity still take priority.
        study.Sample(refresh: false, keepActive: current != null && now - indexSince < 1200);
        if (!study.CanFollow || (current != null && !current.Active(study.Primary)))
        {
            Restore();
            return "镜头暂停 · " + study.Context;
        }

        if (stopped == (fov, percent)) return "镜头参数已被游戏接管";
        if (current == null)
        {
            if (!study.Settled || !Index.Ready) return "等待跟随镜头";
            var set = RigSet.Resolve(data, parts);
            if (set == null) return "等待 FreeLook";
            current = CameraValues.Capture(data, set, study.Primary, study.VerticalFov);
            if (current == null) return "等待镜头同步";
        }
        if (!current.Apply(fov, percent))
        {
            Restore();
            stopped = (fov, percent);
            return "镜头参数已被游戏接管";
        }
        return $"视野 {fov?.ToString() ?? "默认"} · 距离 {percent}%";
    }
}

internal sealed class CameraValues
{
    const int CommonLens = 0xB8, Lens = 0xBC, Orbits = 0x240;
    readonly GameData data;
    readonly Part root;
    readonly Node primary;
    readonly nint array;
    readonly float[] original;
    readonly float[] applied;

    CameraValues(GameData data, Part root, Node primary, nint array, float[] values)
    {
        this.data = data;
        this.root = root;
        this.primary = primary;
        this.array = array;
        original = values;
        applied = (float[])values.Clone();
    }

    static bool OrbitArray(GameReader d, Part owner, nint a) =>
        GameReader.Valid(a) && (a & 7) == 0 && d.Ptr(owner.Instance + Orbits) == a &&
        GameReader.Valid(d.Ptr(a)) && d.Read(a + 16, out nint bounds) && bounds == 0 && d.Ptr(a + 24) == 3;

    public static CameraValues? Capture(GameData d, RigSet set, Node primary, float native)
    {
        var owner = set.Root;
        bool Matches(nint address) => d.Read(address, out Vector4 lens) &&
            Math.Abs(lens.X - native) < .3f && lens.Y is > 0 and < 200 &&
            lens.Z is > 0 and < 3 && lens.W is > 40 and < 100000;
        if (!owner.Valid(d, true) || d.Get<byte>(owner.Instance + CommonLens) != 1 ||
            !Matches(owner.Instance + Lens) || !set.Rigs.All(r => r.Valid(d, true) && Matches(r.Instance + 0xB8)) ||
            !set.Bodies.All(b => b.Valid(d, true))) return null;

        var a = d.Ptr(owner.Instance + Orbits);
        if (!OrbitArray(d, owner, a)) return null;
        float[] values = new float[7];
        if (!d.Read(owner.Instance + Lens, out values[0]) || !(values[0] is > 0 and < 180)) return null;
        float previous = float.PositiveInfinity;
        for (int i = 0; i < 3; ++i)
        {
            if (!d.Read(a + 32 + i * 8, out Vector2 orbit) || !(Math.Abs(orbit.X) < 25 &&
                orbit.X < previous && orbit.Y is > .2f and < 30)) return null;
            values[1 + i * 2] = previous = orbit.X;
            values[2 + i * 2] = orbit.Y;
        }
        return new(d, owner, primary, a, values);
    }

    public bool Active(Node camera) => primary == camera && root.Valid(data, true) &&
        data.Get<byte>(root.Instance + CommonLens) == 1 && OrbitArray(data, root, array);

    nint Address(int i) => i == 0 ? root.Instance + Lens : array + 32 + 4 * (i - 1);

    public bool Apply(int? fov, int percent)
    {
        if (!Active(primary)) return false;
        for (int i = 0; i < original.Length; ++i)
        {
            float next = i == 0 ? fov ?? original[i] : original[i] * (percent / 100f);
            if (next == original[i] && applied[i] == original[i]) continue;
            if (!data.Replace(Address(i), applied[i], next)) return false;
            applied[i] = next;
        }
        return true;
    }

    public void Restore()
    {
        if (!root.Valid(data, false)) return;
        bool orbits = OrbitArray(data, root, array);
        for (int i = 0; i < original.Length; ++i)
        {
            if (applied[i] == original[i] || (i != 0 && !orbits)) continue;
            data.Replace(Address(i), applied[i], original[i]);
        }
    }
}
