using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Covenant.Services;

public sealed class AudioSessionEntry
{
    public string ProcessName { get; set; } = string.Empty;
    public float Volume { get; set; } = 1.0f;
    public bool Muted { get; set; }
}

public static class VolumeMixerService
{
    private const int eRender = 0;
    private const int eMultimedia = 1;
    private const int CLSCTX_ALL = 23;

    private static string BackupPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Covenant", "volume_backup.json");

    private static readonly Dictionary<string, AudioSessionEntry> _snapshot = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object _sync = new();

    public static int CaptureSnapshot(bool onlyUpgradeHealthy = false)
    {
        lock (_sync)
        {
            var existing = onlyUpgradeHealthy ? LoadBackup() : new Dictionary<string, AudioSessionEntry>(StringComparer.OrdinalIgnoreCase);
            var current = ReadCurrentSessions();
            int tracked = 0;

            foreach (var (procName, entry) in current)
            {
                if (onlyUpgradeHealthy && existing.TryGetValue(procName, out var prev))
                {
                    // Protect a previously healthy level (e.g. Firefox 100%, Spotify 80%) from being overwritten by a 0%/1% mod glitch
                    if (prev.Volume >= 0.08f && !prev.Muted && (entry.Volume <= 0.03f || entry.Muted))
                    {
                        continue;
                    }
                }

                existing[procName] = entry;
                tracked++;
            }

            _snapshot.Clear();
            foreach (var kv in existing)
                _snapshot[kv.Key] = kv.Value;

            SaveBackup(_snapshot);
            return tracked;
        }
    }

    public static (int RestoredCount, List<string> Names) RestoreSnapshot()
    {
        lock (_sync)
        {
            var backup = _snapshot.Count > 0 ? new Dictionary<string, AudioSessionEntry>(_snapshot, StringComparer.OrdinalIgnoreCase) : LoadBackup();
            if (backup.Count == 0) return (0, new List<string>());

            var restoredNames = new List<string>();
            var emptyGuid = Guid.Empty;

            IMMDeviceEnumerator? enumerator = null;
            IMMDevice? device = null;
            IAudioSessionManager2? mgr = null;
            IAudioSessionEnumerator? sessionEnum = null;

            try
            {
                enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
                if (enumerator.GetDefaultAudioEndpoint(eRender, eMultimedia, out device) != 0 || device == null)
                    return (0, restoredNames);

                var iidMgr = typeof(IAudioSessionManager2).GUID;
                if (device.Activate(ref iidMgr, CLSCTX_ALL, IntPtr.Zero, out var mgrObj) != 0 || mgrObj == null)
                    return (0, restoredNames);

                mgr = (IAudioSessionManager2)mgrObj;
                if (mgr.GetSessionEnumerator(out sessionEnum) != 0 || sessionEnum == null)
                    return (0, restoredNames);

                sessionEnum.GetCount(out int count);
                for (int i = 0; i < count; i++)
                {
                    object? rawSession = null;
                    try
                    {
                        if (sessionEnum.GetSession(i, out rawSession) != 0 || rawSession == null) continue;
                        var ctrl2 = rawSession as IAudioSessionControl2;
                        var vol = rawSession as ISimpleAudioVolume;
                        if (ctrl2 == null || vol == null) continue;

                        if (ctrl2.GetProcessId(out uint pid) != 0 || pid == 0) continue;
                        string? procName = TryGetProcessName((int)pid);
                        if (string.IsNullOrWhiteSpace(procName)) continue;
                        if (!backup.TryGetValue(procName, out var saved)) continue;

                        vol.GetMasterVolume(out float curVol);
                        vol.GetMute(out bool curMute);

                        if (Math.Abs(curVol - saved.Volume) > 0.01f || curMute != saved.Muted)
                        {
                            vol.SetMasterVolume(Math.Clamp(saved.Volume, 0f, 1f), ref emptyGuid);
                            vol.SetMute(saved.Muted, ref emptyGuid);
                            if (!restoredNames.Contains(procName, StringComparer.OrdinalIgnoreCase))
                                restoredNames.Add(procName);
                        }
                    }
                    catch { }
                    finally
                    {
                        if (rawSession != null && Marshal.IsComObject(rawSession))
                            Marshal.ReleaseComObject(rawSession);
                    }
                }
            }
            catch { }
            finally
            {
                if (sessionEnum != null && Marshal.IsComObject(sessionEnum)) Marshal.ReleaseComObject(sessionEnum);
                if (mgr != null && Marshal.IsComObject(mgr)) Marshal.ReleaseComObject(mgr);
                if (device != null && Marshal.IsComObject(device)) Marshal.ReleaseComObject(device);
                if (enumerator != null && Marshal.IsComObject(enumerator)) Marshal.ReleaseComObject(enumerator);
            }

            return (restoredNames.Count, restoredNames);
        }
    }

    private static Dictionary<string, AudioSessionEntry> ReadCurrentSessions()
    {
        var result = new Dictionary<string, AudioSessionEntry>(StringComparer.OrdinalIgnoreCase);

        IMMDeviceEnumerator? enumerator = null;
        IMMDevice? device = null;
        IAudioSessionManager2? mgr = null;
        IAudioSessionEnumerator? sessionEnum = null;

        try
        {
            enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            if (enumerator.GetDefaultAudioEndpoint(eRender, eMultimedia, out device) != 0 || device == null)
                return result;

            var iidMgr = typeof(IAudioSessionManager2).GUID;
            if (device.Activate(ref iidMgr, CLSCTX_ALL, IntPtr.Zero, out var mgrObj) != 0 || mgrObj == null)
                return result;

            mgr = (IAudioSessionManager2)mgrObj;
            if (mgr.GetSessionEnumerator(out sessionEnum) != 0 || sessionEnum == null)
                return result;

            sessionEnum.GetCount(out int count);
            for (int i = 0; i < count; i++)
            {
                object? rawSession = null;
                try
                {
                    if (sessionEnum.GetSession(i, out rawSession) != 0 || rawSession == null) continue;
                    var ctrl2 = rawSession as IAudioSessionControl2;
                    var vol = rawSession as ISimpleAudioVolume;
                    if (ctrl2 == null || vol == null) continue;

                    if (ctrl2.GetProcessId(out uint pid) != 0 || pid == 0) continue;
                    string? procName = TryGetProcessName((int)pid);
                    if (string.IsNullOrWhiteSpace(procName) || procName.Equals("Covenant", StringComparison.OrdinalIgnoreCase))
                        continue;

                    vol.GetMasterVolume(out float level);
                    vol.GetMute(out bool muted);

                    if (!result.TryGetValue(procName, out var prev) || level > prev.Volume)
                    {
                        result[procName] = new AudioSessionEntry
                        {
                            ProcessName = procName,
                            Volume = Math.Clamp(level, 0f, 1f),
                            Muted = muted
                        };
                    }
                }
                catch { }
                finally
                {
                    if (rawSession != null && Marshal.IsComObject(rawSession))
                        Marshal.ReleaseComObject(rawSession);
                }
            }
        }
        catch { }
        finally
        {
            if (sessionEnum != null && Marshal.IsComObject(sessionEnum)) Marshal.ReleaseComObject(sessionEnum);
            if (mgr != null && Marshal.IsComObject(mgr)) Marshal.ReleaseComObject(mgr);
            if (device != null && Marshal.IsComObject(device)) Marshal.ReleaseComObject(device);
            if (enumerator != null && Marshal.IsComObject(enumerator)) Marshal.ReleaseComObject(enumerator);
        }

        return result;
    }

    private static string? TryGetProcessName(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            return p.ProcessName;
        }
        catch
        {
            return null;
        }
    }

    private static Dictionary<string, AudioSessionEntry> LoadBackup()
    {
        try
        {
            if (File.Exists(BackupPath))
            {
                var list = JsonSerializer.Deserialize<List<AudioSessionEntry>>(File.ReadAllText(BackupPath));
                if (list != null)
                {
                    var dict = new Dictionary<string, AudioSessionEntry>(StringComparer.OrdinalIgnoreCase);
                    foreach (var item in list)
                    {
                        if (!string.IsNullOrWhiteSpace(item.ProcessName))
                            dict[item.ProcessName] = item;
                    }
                    return dict;
                }
            }
        }
        catch { }
        return new Dictionary<string, AudioSessionEntry>(StringComparer.OrdinalIgnoreCase);
    }

    private static void SaveBackup(Dictionary<string, AudioSessionEntry> data)
    {
        try
        {
            var dir = Path.GetDirectoryName(BackupPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(BackupPath, JsonSerializer.Serialize(data.Values.ToList(), new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    [ComImport]
    [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumerator { }

    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        int EnumAudioEndpoints(int dataFlow, int dwStateMask, out IntPtr ppDevices);
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppDevice);
    }

    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
    }

    [Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionManager2
    {
        int GetAudioSessionControl(IntPtr audioSessionGuid, int streamFlags, out IntPtr sessionControl);
        int GetSimpleAudioVolume(IntPtr audioSessionGuid, int streamFlags, out IntPtr audioVolume);
        int GetSessionEnumerator(out IAudioSessionEnumerator sessionEnum);
    }

    [Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEnumerator
    {
        int GetCount(out int sessionCount);
        int GetSession(int sessionIndex, [MarshalAs(UnmanagedType.IUnknown)] out object session);
    }

    [Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl2
    {
        int GetState(out int pRetVal);
        int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string value, ref Guid eventContext);
        int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string value, ref Guid eventContext);
        int GetGroupingParam(out Guid pRetVal);
        int SetGroupingParam(ref Guid overrideValue, ref Guid eventContext);
        int RegisterAudioSessionNotification(IntPtr newNotifications);
        int UnregisterAudioSessionNotification(IntPtr newNotifications);
        int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        int GetProcessId(out uint pRetVal);
    }

    [Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISimpleAudioVolume
    {
        int SetMasterVolume(float fLevel, ref Guid eventContext);
        int GetMasterVolume(out float pfLevel);
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid eventContext);
        int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
    }
}
