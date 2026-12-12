using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using System;
using System.Collections.Generic;
using System.Management;

namespace Lively.Helpers
{
    public static class SystemAudioUtil
    {
        public static bool HasExternalAudio(Func<WallpaperAudioSources> getSources)
        {
            var audible = new HashSet<int>();
            using var enumerator = new MMDeviceEnumerator();
            foreach (var device in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                using (device)
                {
                    Dictionary<string, int> owners = null;
                    var sessions = device.AudioSessionManager.Sessions;
                    for (int i = 0; i < sessions.Count; i++)
                    {
                        using var session = sessions[i];
                        if (session.State != AudioSessionState.AudioSessionStateActive ||
                            session.SimpleAudioVolume.Mute || session.AudioMeterInformation.MasterPeakValue <= 0.001f)
                            continue;

                        owners ??= Common.Helpers.VolumeMixerUtil.GetSingleProcessSessions(device.ID);
                        if (!owners.TryGetValue(session.GetSessionInstanceIdentifier, out int pid))
                            return true;
                        audible.Add(pid);
                    }
                }
            }

            if (audible.Count == 0)
                return false;

            var sources = getSources();
            return sources.HasExternalAudio(audible, sources.HasBrowserHosts ? GetBrowserParents() : new Dictionary<int, int>());
        }

        private static Dictionary<int, int> GetBrowserParents()
        {
            // A shared executable name alone never establishes ownership. Require a live
            // chain to a wallpaper host and reject parent IDs recycled after child creation.
            using var searcher = new ManagementObjectSearcher(
                "SELECT ProcessId, ParentProcessId, CreationDate, Name FROM Win32_Process WHERE " +
                "Name='msedgewebview2.exe' OR Name='CefSharp.BrowserSubprocess.exe' OR " +
                "Name='Lively.Player.WebView2.exe' OR Name='Lively.Player.CefSharp.exe'");
            searcher.Options.Timeout = TimeSpan.FromSeconds(3);
            using var processes = searcher.Get();
            var created = new Dictionary<int, DateTime>();
            var children = new Dictionary<int, int>();
            foreach (var process in processes)
            {
                using (process)
                {
                    if (process["CreationDate"] is not string timestamp)
                        continue;

                    int pid = (int)(uint)process["ProcessId"];
                    created[pid] = ManagementDateTimeConverter.ToDateTime(timestamp);
                    if (!((string)process["Name"]).StartsWith("Lively.Player.", StringComparison.OrdinalIgnoreCase))
                        children[pid] = (int)(uint)process["ParentProcessId"];
                }
            }

            var parents = new Dictionary<int, int>();
            foreach (var (child, parent) in children)
            {
                if (created.TryGetValue(parent, out var start) && start <= created[child])
                    parents[child] = parent;
            }
            return parents;
        }
    }
}
