using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace BetterPetitPlanet;

[Flags]
internal enum Role { None = 0, Hud = 1, Special = 2, Uid = 4, Key = 8, TopLabel = 16 }

internal static class Match
{
    static readonly Regex Cleanup = new(@"(\(clone\)|\(\s*\d*\s*\)|[_ \-.\d])", RegexOptions.Compiled);
    internal const string ChatButton = "/mainpage/entrancepanel/bottomui/left/btnchaticon";
    internal const string ShowMouse = "/playercontrollerscene/keymouseinput/showmouse";
    internal const string TopButtons = "/mainpage/entrancepanel/top/toplinebtn/";
    static readonly Regex Caption = new(
        @"^(?:(?:txt|text|tmp|label)(?:btn|button|func|function|entry|entrance|icon|main|menu|page)?(?:name|title|label|desc|description|caption|displayname|str|text|content|\(tmp\))?|(?:btn|button|icon|func|function|entry|entrance)?(?:name|title|desc|description|caption)(?:txt|text|label|tmp)?)$",
        RegexOptions.Compiled);
    public static string Token(string name) => Cleanup.Replace(name.ToLowerInvariant(), "");
    public static bool IsCaption(string token) => Caption.IsMatch(token);
    public static Role Classify(string token)
    {
        if (token is "mainui" or "uimain" or "mainhud" or "hudmain" or "gamehud" or "mainpage"
            or "mainuipage" or "mainuipanel" or "mainview" or "mainuiview" or "hud" or "hudpanel"
            or "ingamehud" or "maininterface" or "gameplayhud" or "mainhudpanel") return Role.Hud;
        if (token is "uid" or "txtuid" or "uidtxt" or "uidtext" or "textuid" or "playeruid"
            or "uidlabel" or "uidwatermark" or "watermarkuid" or "uidroot" or "uidpanel"
            or "uidgroup" or "uidinfo" or "lbuid" or "labeluid" or "playeruidtext" or "uidview"
            or "useruid" or "uidnumber" or "uidstr" or "uidtag") return Role.Uid;
        // The backplate and key label belong to one ShortCutInfo. KeyMap / ImgMap
        // are interchangeable content, not additional prompts.
        if (token is "shortcutinfo" or "showmouse") return Role.Key;
        if (token is "phonepage" or "loadingnewpage" or "camerapage") return Role.Special;
        if (Special.IsMatch(token)) return Role.Special;
        return Role.None;
    }

    static readonly Regex Special = new(
        @"^(?:ui|page|panel|view|vcam|camera|wnd|mode)*(?:cutscene|cinematic|story|perform|timeline|dialog|dialogue|talk|conversation|npcdialog|photo|photograph|takephoto|selfie|build|building|construction|planetdesign|planetedit|planetmaker|furnitureedit|decorate|decoration|remodel|placement|edit|aim|aiming|fishing|fish|tutorial|loading|login|map|characterpreview|minigame|focus|scripted|blend)(?:ui|hud|page|panel|view|window|mode|root|camera|vcam|canvas|screen|playing|play|group|controller|dialog|wnd)*$",
        RegexOptions.Compiled);
    public static bool Eligible(Role role, string path)
    {
        if (role == Role.Special)
        {
            // SDK webviews, nested loading spinners and the quest tutorial
            // stay alive during gameplay. Only actual pages and camera modes count.
            if (path.StartsWith("/mihoyo") || path.Contains("/mainpage/")) return false;
            string leaf = path[(path.LastIndexOf('/') + 1)..];
            if (path.Contains("/canvas/"))
                return path.EndsWith("/ordertrans/" + leaf) &&
                    (leaf.EndsWith("page") || leaf.EndsWith("view") || leaf.EndsWith("panel"));
            return leaf.EndsWith("camera") || leaf.EndsWith("vcam") || leaf.EndsWith("mode")
                || leaf is "cutscene" or "cinematic" or "scripted" or "timeline";
        }
        // Only the badge under the chat entrance is a shortcut. Chat messages
        // and the button itself must not be affected by this exception.
        if (role == Role.Key && path.EndsWith(ChatButton + "/shortcutinfo")) return true;
        // Alt and its "显示鼠标" description form one hint. Never move
        // its nested shortcut independently of the host.
        if (role == Role.Key && path.EndsWith(ShowMouse)) return true;
        if (role == Role.Key && path.Contains(ShowMouse + "/")) return false;
        if (role == Role.TopLabel)
        {
            int offset = path.IndexOf(TopButtons, StringComparison.Ordinal);
            if (offset < 0) return false;
            string[] parts = path[(offset + TopButtons.Length)..].Split('/');
            if (parts.Length < 2 || !(parts[0] == "mainpagebtn" || parts[0].StartsWith("btn"))) return false;
            if (parts.Any(t => t.Contains("shortcut") || t.Contains("redpoint") || t.Contains("reddot") ||
                t.Contains("badge") || t.Contains("count") || t.Contains("timer") || t.Contains("cooldown") ||
                t.Contains("notice") || t.Contains("progress") || t.Contains("level") ||
                t.Contains("time") || t.Contains("num") || t.Contains("price"))) return false;
            return IsCaption(parts[^1]) && !parts[1..^1].Any(IsCaption);
        }
        if (path.Contains("login") || path.Contains("friend") || path.Contains("profile")
            || path.Contains("chat") || path.Contains("account") || path.Contains("settings")
            || path.Contains("tutorial") || path.Contains("rebinding") || path.Contains("keyconfig"))
            return false;
        if (role == Role.Key)
            return path.EndsWith("/shortcutinfo") &&
                (path.Contains("/mainpage/") || path.Contains("/playercontrollerscene/keymouseinput/"));
        return role != Role.Uid || path.Contains("canvas") || path.Contains("/ui")
            || path.Contains("hud") || path.Contains("watermark");
    }
}

internal readonly record struct Node(nint Object, int Id, nint Transform, nint NamePtr)
{
    public bool Alive(GameReader d, bool active = true) =>
        Object != 0 && d.Ptr(Object) == d.Unity + GameBuild.GameObjectVtable &&
        d.Get<int>(Object + 8) == Id && d.Ptr(Object + 0x28) == Transform &&
        d.Ptr(Transform + 0x28) == Object && d.Ptr(Object + 0x50) == NamePtr &&
        (!active || d.Get<byte>(Object + 0x47) == 1);

    public nint Trs(GameReader d)
    {
        nint type = d.Ptr(Transform) - d.Unity;
        if (type != GameBuild.RectVtable && type != GameBuild.TransformVtable) return 0;
        var hierarchy = d.Ptr(Transform + 0x30);
        if (!GameReader.Valid(hierarchy) || !d.Read(Transform + 0x38, out uint index) || index > 1000000)
            return 0;
        var trs = d.Ptr(hierarchy + 0x18);
        // A Transform can move to another hierarchy when reparented.
        if (!GameReader.Valid(trs) || (trs & 15) != 0 ||
            d.Ptr(Transform + 0x30) != hierarchy || d.Get<uint>(Transform + 0x38) != index) return 0;
        return trs + (int)index * 48;
    }
}

internal sealed class SceneIndex(GameReader d, bool logHud = false, Action<Node,string>? onWorldNode = null, bool includeHud = false)
{
    [StructLayout(LayoutKind.Explicit, Size = 0x70)]
    struct ObjectHeader
    {
        [FieldOffset(0)] public nint Vtable;
        [FieldOffset(8)] public int Id;
        [FieldOffset(0x28)] public nint Transform;
        [FieldOffset(0x47)] public byte Active;
        [FieldOffset(0x50)] public nint Name;
        [FieldOffset(0x58)] public nint Previous;
        [FieldOffset(0x68)] public nint Owner;
    }

    readonly Dictionary<nint, (Node Node, Role Role)> _tracked = new();
    readonly Dictionary<Node,nint> _hudParents = new();
    public bool Contains(Node node, Role role) =>
        _tracked.TryGetValue(node.Object, out var item) && item == (node, role);
    readonly HashSet<string> _logged = new();
    nint _manager, _head, _cursor;
    // Keep several boundaries because the newest effect is often also the first to disappear.
    readonly Dictionary<nint,(int Id, nint Previous)> _boundary = new();
    readonly List<(nint Link, int Id, nint Previous)> _newest = new(32);
    int _visited;
    public bool Ready => _head != 0 && _cursor == 0;
    public readonly List<(Node Node, Role Role)> Active = new();

    public string Name(nint obj)
    {
        var ptr = d.Ptr(obj + 0x50);
        return Text(ptr);
    }

    string Text(nint ptr)
    {
        Span<byte> name = stackalloc byte[96];
        if (!d.ReadBytes(ptr, name)) return "";
        int length = name.IndexOf((byte)0);
        return length > 0 ? Encoding.UTF8.GetString(name[..length]) : "";
    }

    public Node Identify(nint obj) => d.Read(obj, out ObjectHeader h) &&
        h.Vtable == d.Unity + GameBuild.GameObjectVtable && h.Id != 0
            ? new(obj, h.Id, h.Transform, h.Name) : default;

    public string PathOf(Node node)
    {
        var path = "";
        var tr = node.Transform;
        for (int i = 0; i < 20 && GameReader.Valid(tr); i++)
        {
            var obj = d.Ptr(tr + 0x28);
            if (d.Ptr(obj) != d.Unity + GameBuild.GameObjectVtable) break;
            path = "/" + Match.Token(Name(obj)) + path;
            tr = d.Ptr(tr + 0x88);
        }
        return path;
    }

    // An input hint can briefly open this overlay when the game loses focus.
    // Only exempt the weak hint when it is the sole active panel on this page.
    bool WeakHintOnly(Node page)
    {
        if (!d.Read(page.Transform + 0x78, out nint count) || count is < 1 or > 64) return false;
        nint children = d.Ptr(page.Transform + 0x68);
        if (!GameReader.Valid(children)) return false;
        bool hint = false;
        for (int i = 0; i < count; ++i)
        {
            var tr = d.Ptr(children + i * 8);
            var child = Identify(d.Ptr(tr + 0x28));
            if (child == default || child.Transform != tr || d.Ptr(tr + 0x88) != page.Transform) return false;
            if (!child.Alive(d)) continue;
            if (Match.Token(Text(child.NamePtr)) != "weaktutorialpanel") return false;
            hint = true;
        }
        return hint;
    }

    public string? BlockingPage { get; private set; }

    void Track(Node node, Role role, string path)
    {
        if (_tracked.TryGetValue(node.Object, out var old)) _hudParents.Remove(old.Node);
        _tracked[node.Object] = (node, role);
        if (role is Role.TopLabel or Role.Key) _hudParents[node] = d.Ptr(node.Transform + 0x88);
        Note(role + " " + path);
    }

    void TrackShortcut(Node badge)
    {
        if (Contains(badge, Role.Key)) return;
        string path = PathOf(badge);
        if (path.EndsWith(Match.ShowMouse + "/shortcutinfo"))
        {
            nint tr = d.Ptr(badge.Transform + 0x88);
            Node host = Identify(d.Ptr(tr + 0x28));
            if (host.Transform == tr && d.Ptr(tr) == d.Unity + GameBuild.RectVtable &&
                host.Alive(d, false) && PathOf(host).EndsWith(Match.ShowMouse))
                Track(host, Role.Key, PathOf(host));
        }
        else if (Match.Eligible(Role.Key, path)) Track(badge, Role.Key, path);
    }

    // Inspect a newly attached button locally. Pooled keycaps can be inactive
    // while the host is added, so the active-object list alone is insufficient.
    void ObserveButton(Node parent, string path, int levels)
    {
        if (levels <= 0 || !d.Read(parent.Transform + 0x78, out nint count) || count < 1 || count > 64) return;
        nint children = d.Ptr(parent.Transform + 0x68);
        if (!GameReader.Valid(children)) return;
        for (int i = 0; i < count; i++)
        {
            nint tr = d.Ptr(children + i * 8);
            if (d.Ptr(tr) != d.Unity + GameBuild.RectVtable || d.Ptr(tr + 0x88) != parent.Transform) continue;
            Node child = Identify(d.Ptr(tr + 0x28));
            if (child.Transform != tr || !child.Alive(d, false)) continue;
            string token = Match.Token(Text(child.NamePtr));
            string sub = path + "/" + token;
            if (sub.EndsWith(Match.ShowMouse)) { Track(child, Role.Key, sub); continue; }
            if (token == "shortcutinfo")
            {
                if (Match.Eligible(Role.Key, sub)) Track(child, Role.Key, sub);
                continue;
            }
            if (!sub.Contains(Match.TopButtons)) continue;
            if (Match.Eligible(Role.TopLabel, sub)) Track(child, Role.TopLabel, sub);
            else
            {
                Note("top child " + sub);
                ObserveButton(child, sub, levels - 1);
            }
        }
    }

    string? _lastState;
    int _lines;
    public void State(string message)
    {
        if (message == _lastState) return;
        _lastState = message;
        Log("state " + message);
    }

    // Record scene identifiers only. Never read labels, account strings, or displayed UID values.
    public void Note(string message)
    {
        if (logHud && _logged.Count < 500 && _logged.Add(message)) Log(message);
    }

    void Log(string message)
    {
        if (!logHud || _lines >= 1500) return;
        try
        {
            Directory.CreateDirectory(Settings.Folder);
            var log = Path.Combine(Settings.Folder, "scene.log");
            if (_lines == 0) File.WriteAllText(log, $"Better Petit Planet v{Settings.Version} | PID {Environment.ProcessId} | PetitPlanet CN 1.0.0\n");
            File.AppendAllText(log, DateTime.Now.ToString("HH:mm:ss ") + message + Environment.NewLine);
            ++_lines;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public void Refresh()
    {
        Active.Clear();
        BlockingPage = null;
        var manager = d.Ptr(d.Unity + GameBuild.Objects);
        if (_manager != manager)
        {
            if (GameReader.Valid(manager)) Note("active objects available");
            _manager = manager;
            _head = _cursor = 0;
            _boundary.Clear();
            _tracked.Clear();
            _hudParents.Clear();
        }
        if (!GameReader.Valid(manager)) return;
        // Newly activated, untagged objects are linked at the back of the active list.
        // Start at the newest entry, stop at the last boundary. No repeating Canvas traversal.
        var sentinel = manager + 0x20;
        var newest = d.Ptr(sentinel);
        if (!GameReader.Valid(newest)) { _head = _cursor = 0; return; }
        if (_cursor == 0 && newest != _head)
        {
            _newest.Clear();
            _head = _cursor = newest;
            _visited = 0;
        }
        for (int i = 0; _cursor != 0 && i < 2048; ++i)
        {
            if (_cursor == sentinel)
            {
                _boundary.Clear();
                _cursor = 0;
                break;
            }
            nint obj = _cursor - 0x58;
            if (++_visited > 100000 || !d.Read(obj, out ObjectHeader h) || h.Owner != obj ||
                h.Vtable != d.Unity + GameBuild.GameObjectVtable || !GameReader.Valid(h.Previous))
            {
                _newest.Clear();
                _cursor = _head = 0;
                break;
            }
            if (_boundary.TryGetValue(_cursor, out var boundary) && boundary == (h.Id, h.Previous)
                && (_tracked.ContainsKey(obj) || _cursor != _head))
            {
                _cursor = 0;
                break;
            }
            if (_newest.Count < 32) _newest.Add((_cursor, h.Id, h.Previous));
            _cursor = h.Previous;
            if (h.Id == 0 || h.Active != 1 || !GameReader.Valid(h.Transform)) continue;
            bool rect = d.Ptr(h.Transform) == d.Unity + GameBuild.RectVtable;
            string token = Match.Token(Text(h.Name));
            var role = Match.Classify(token);
            var node = new Node(obj, h.Id, h.Transform, h.Name);
            if (onWorldNode != null)
            {
                if (!rect) onWorldNode(node, token);
                if (!includeHud && role is not (Role.Special or Role.Hud)) continue;
            }
            if (rect && token is "btnchaticon" or "mainpagebtn" or "toplinebtn" or "keymouseinput")
            {
                string host = PathOf(node);
                if (host.EndsWith(Match.ChatButton) || host.EndsWith("/playercontrollerscene/keymouseinput"))
                    ObserveButton(node, host, 1);
                if (host.EndsWith(Match.TopButtons + "mainpagebtn")) ObserveButton(node, host, 4);
                if ((host + "/").EndsWith(Match.TopButtons)) ObserveButton(node, host, 5);
            }
            if (rect && token is "keymap" or "imgmap")
            {
                nint parentTr = d.Ptr(node.Transform + 0x88);
                Node badge = Identify(d.Ptr(parentTr + 0x28));
                if (badge.Transform == parentTr && d.Ptr(parentTr) == d.Unity + GameBuild.RectVtable &&
                    !Contains(badge, Role.Key) && Match.Token(Text(badge.NamePtr)) == "shortcutinfo")
                {
                    TrackShortcut(badge);
                }
            }
            // A late-created caption may enter the active list without its
            // already indexed button. Only follow the new label's ancestors.
            if (rect && role == Role.None && Match.IsCaption(token) && !Contains(node, Role.TopLabel))
            {
                nint tr = node.Transform;
                for (int depth = 0; depth < 4; depth++)
                {
                    tr = d.Ptr(tr + 0x88);
                    if (!GameReader.Valid(tr)) break;
                    if (Match.Token(Name(d.Ptr(tr + 0x28))) != "mainpagebtn") continue;
                    string sub = PathOf(node);
                    if (Match.Eligible(Role.TopLabel, sub)) Track(node, Role.TopLabel, sub);
                    break;
                }
            }
            if (role is Role.Uid or Role.Key or Role.Hud && !rect) continue;
            if (role == Role.Key && token == "shortcutinfo") { TrackShortcut(node); continue; }
            if (role == Role.None)
            {
                if (token.Contains("shortcut") || token.Contains("hotkey") || token.Contains("watermark") ||
                    token.EndsWith("uid") || token.Contains("keymap") || token.Contains("mainui") ||
                    token.Contains("camera") || token.EndsWith("hud") || token.Contains("keytip") ||
                    token.Contains("keyicon") || token.Contains("cutscene") || token.EndsWith("dialogue"))
                    Note("candidate " + PathOf(node));
                continue;
            }
            string path = PathOf(node);
            if (!Match.Eligible(role, path)) continue;
            Track(node, role, path);
        }
        if (_cursor == 0 && _newest.Count > 0)
        {
            if (_boundary.Count + _newest.Count > 96) _boundary.Clear();
            foreach (var (link,id,previous) in _newest) _boundary[link] = (id,previous);
            _newest.Clear();
        }
        foreach (var item in _tracked.Values)
        {
            bool pinned = _hudParents.TryGetValue(item.Node, out nint parent);
            if (!item.Node.Alive(d, !pinned) || (pinned && d.Ptr(item.Node.Transform + 0x88) != parent))
            {
                _tracked.Remove(item.Node.Object);
                _hudParents.Remove(item.Node);
                continue;
            }
            if (pinned && d.Get<byte>(item.Node.Object + 0x47) != 1) continue;
            if (item.Role == Role.Special)
            {
                // A page may remain active in the object pool at zero scale.
                var trs = item.Node.Trs(d);
                if (trs != 0 && d.Read(trs + 32, out Vector3 scale)
                    && (Math.Abs(scale.X) < 0.001f || Math.Abs(scale.Y) < 0.001f)) continue;
                var path = PathOf(item.Node);
                if (path == "/uiroot/canvas/infolayer/ordertrans/tutorialpage" && WeakHintOnly(item.Node)) continue;
                BlockingPage ??= path;
            }
            Active.Add(item);
        }
    }
}
