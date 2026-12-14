using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace BetterPetitPlanet;

internal static class GameSession
{
    static bool SamePath(string? left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    static Process? Find(string path)
    {
        Process? found = null;
        foreach (var p in Process.GetProcessesByName("PetitPlanet"))
        {
            try
            {
                if (found == null && SamePath(p.MainModule?.FileName, path))
                    found = p;
            }
            catch (InvalidOperationException) { }
            finally { if (p != found) p.Dispose(); }
        }
        return found;
    }

    public static bool Running(string path)
    {
        try { using var game = Find(path); return game != null; }
        catch (Win32Exception) { return true; }
    }

    public static void Run(string path, Func<Settings> settings, Action started, CancellationToken stop)
    {
        string dir = Path.GetDirectoryName(path)!;
        using var game = Find(path) ?? Process.Start(new ProcessStartInfo(path)
            { WorkingDirectory = dir, UseShellExecute = true }) ?? throw new IOException("游戏启动失败");
        if (!SamePath(game.MainModule?.FileName, path)) throw new IOException("游戏路径不一致");
        started();
        bool Wait(int ms) => stop.WaitHandle.WaitOne(ms) || game.HasExited;
        GameData? data = null;
        Scene? scene = null;
        bool conflict = false;
        long nextCheck = 0;
        try
        {
            while (!stop.IsCancellationRequested && !game.HasExited)
            {
                var s = settings();
                if (s.Unlock && Environment.TickCount64 >= nextCheck)
                {
                    var others = Process.GetProcessesByName("PetitPlanetFPSUnlocker");
                    conflict = others.Length > 0;
                    foreach (var p in others) p.Dispose();
                    nextCheck = Environment.TickCount64 + 3000;
                }
                if (data == null && s.Any)
                {
                    nint unity = 0;
                    foreach (ProcessModule m in game.Modules)
                        if (SamePath(m.FileName, Path.Combine(dir, "UnityPlayer.dll"))) unity = m.BaseAddress;
                    if (unity == 0)
                    {
                        if (Wait(400)) break;
                        game.Refresh();
                        continue;
                    }
                    data = new LiveGameData(game.Id, unity);
                    scene = new Scene(data);
                }
                var messages = new List<string>();
                if (data != null)
                {
                    int? fps = s.Unlock && !conflict ? s.Fps : null;
                    data.FrameRate(fps);
                    if (s.Unlock) messages.Add(conflict ? "请退出旧解帧器" : $"目标 {fps} FPS");
                    scene!.Update(s, messages);
                }
                int interval = s.ChangeFov || s.ChangeDistance ? 150 : s.Any ? 250 : 500;
                // Only the brief return transition needs intermediate camera samples.
                long due = Environment.TickCount64 + interval;
                while (scene?.CameraDelay is int delay && Environment.TickCount64 + delay < due)
                {
                    if (Wait(delay)) return;
                    scene.UpdateCamera(settings());
                }
                if (Wait((int)Math.Max(0, due - Environment.TickCount64))) break;
            }
        }
        finally
        {
            using (data)
            {
                if (!game.HasExited && data != null)
                {
                    try { scene?.Restore(); }
                    finally { data.FrameRate(null); }
                }
            }
        }
    }
}

// Data only. No executable patches, allocations, remote calls or changes to installed files.
internal sealed class LiveGameData : GameData
{
    [DllImport("kernel32", SetLastError = true)]
    static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32", SetLastError = true)]
    static extern unsafe bool ReadProcessMemory(SafeProcessHandle process, nint location,
        void* output, nuint length, out nuint count);
    [DllImport("kernel32", SetLastError = true)]
    static extern unsafe bool WriteProcessMemory(SafeProcessHandle process, nint location,
        void* input, nuint length, out nuint count);

    readonly SafeProcessHandle _process;
    public LiveGameData(int pid, nint unity) : base(unity)
    {
        _process = OpenProcess(0x10 | 0x20 | 0x08, false, pid);
        if (_process.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error(), "无法访问游戏数据，已停止增强");
    }

    public override unsafe bool ReadBytes(nint address, Span<byte> bytes)
    {
        fixed (byte* buffer = bytes)
            return Valid(address) && ReadProcessMemory(_process, address, buffer, (nuint)bytes.Length, out var n)
                && n == (nuint)bytes.Length;
    }

    protected override unsafe bool Write<T>(nint address, T to)
    {
        if (!WriteProcessMemory(_process, address, &to, (nuint)sizeof(T), out var n) || n != (nuint)sizeof(T))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "游戏拒绝写入，增强已停止");
        return true;
    }
    public override void Dispose() => _process.Dispose();
}

internal abstract class GameData(nint unity) : GameReader(unity)
{
    int? _original, _applied;
    protected abstract bool Write<T>(nint address, T to) where T : unmanaged;

    internal bool Replace<T>(nint address, T from, T to) where T : unmanaged, IEquatable<T>
    {
        if (!Read(address, out T current) || !current.Equals(from)) return false;
        return from.Equals(to) || Write(address, to);
    }

    public void FrameRate(int? target)
    {
        if (target == null && _applied == null) return;
        var location = Unity + GameBuild.Fps;
        if (!Read(location, out int current) || current is < -1 or > 100000)
            throw new InvalidDataException("帧率数据不可用，已停止增强");
        if (target is int rate)
        {
            if (current == rate) return;
            if (!Replace(location, current, rate)) return;
            if (current != _applied) _original = current;
            _applied = rate;
        }
        else
        {
            if (current == _applied && _original.HasValue) Replace(location, current, _original.Value);
            _original = _applied = null;
        }
    }
}
