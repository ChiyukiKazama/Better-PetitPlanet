using System.Numerics;

namespace BetterPetitPlanet;

internal sealed class Scene
{
    readonly GameData d;
    readonly FollowCamera _camera;
    readonly SceneIndex _index;

    public Scene(GameData data)
    {
        d = data;
        _camera = new(data);
        _index = _camera.Index;
    }
    readonly record struct Hidden(Role Role, Vector3 Original);
    readonly Dictionary<Node, Hidden> _hidden = new();
    static readonly Vector3 Tiny = new(0.0001f, 0.0001f, 1f);
    const float OffscreenX = -65536;
    bool _inUse;
    int _uidCount, _hintCount, _labelCount;

    public int? CameraDelay => _camera.CameraDelay;

    public void UpdateCamera(Settings s)
    {
        _index.Refresh();
        _camera.Update(s, Environment.TickCount64);
    }

    public void Update(Settings s, List<string> messages)
    {
        if (!s.HideUid && !s.HideHints && !s.HideTopLabels && !s.ChangeFov && !s.ChangeDistance)
        {
            if (_inUse) Restore();
            return;
        }
        _inUse = true;
        _index.Refresh();
        if (s.ChangeFov || s.ChangeDistance) messages.Add(_camera.Update(s, Environment.TickCount64));
        else _camera.Restore();
        UpdateHud(s);
        if (s.HideUid) messages.Add(_uidCount == 0 ? "未定位 UID" : $"UID ×{_uidCount}");
        if (s.HideHints) messages.Add(_hintCount == 0 ? "未定位键帽" : $"键帽 ×{_hintCount}");
        if (s.HideTopLabels) messages.Add($"右上角文字 ×{_labelCount}");
        _index.State(string.Join(" · ", messages));
    }

    void UpdateHud(Settings s)
    {
        bool Enabled(Role role) => role switch
        {
            Role.Uid => s.HideUid,
            Role.Key => s.HideHints,
            Role.TopLabel => s.HideTopLabels,
            _ => false
        };
        _uidCount = _hintCount = _labelCount = 0;
        foreach (var (node, original) in _hidden)
        {
            if (Enabled(original.Role) && _index.Contains(node, original.Role)) continue;
            RestoreHud(node, original);
            _hidden.Remove(node);
        }

        foreach (var (node, role) in _index.Active)
        {
            if (!Enabled(role)) continue;
            var trs = node.Trs(d);
            if (trs == 0) continue;
            if (role is Role.Key or Role.TopLabel)
            {
                // Translate only the requested badge or caption, never the button.
                if (!d.Read(trs, out float x)) continue;
                if (x != OffscreenX)
                {
                    if (!(Math.Abs(x) < 16384) || !node.Alive(d) || node.Trs(d) != trs ||
                        !d.Replace(trs, x, OffscreenX)) continue;
                    _hidden[node] = new(role, new(x, 0, 0));
                }
                if (_hidden.ContainsKey(node))
                {
                    if (role == Role.Key) ++_hintCount;
                    else ++_labelCount;
                }
            }
            else
            {
                if (!d.Read(trs + 32, out Vector3 scale)) continue;
                if (scale != Tiny)
                {
                    if (!(Math.Abs(scale.X) is > 0.01f and < 16 && Math.Abs(scale.Y) is > 0.01f and < 16
                        && Math.Abs(scale.Z) is < 16)) continue;
                    if (!node.Alive(d) || node.Trs(d) != trs || !d.Replace(trs + 32, scale, Tiny)) continue;
                    _hidden[node] = new(role, scale);
                }
                if (_hidden.ContainsKey(node)) ++_uidCount;
            }
        }
    }

    void RestoreHud(Node node, Hidden saved)
    {
        if (!node.Alive(d, false)) return;
        var trs = node.Trs(d);
        if (trs == 0) return;
        if (saved.Role is Role.Key or Role.TopLabel) d.Replace(trs, OffscreenX, saved.Original.X);
        else d.Replace(trs + 32, Tiny, saved.Original);
    }

    public void Restore()
    {
        try { _camera.Restore(); }
        finally { foreach (var (node, original) in _hidden) RestoreHud(node, original); }
        _hidden.Clear();
        _inUse = false;
    }
}
