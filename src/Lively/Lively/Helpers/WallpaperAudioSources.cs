using System.Collections.Generic;
using System.Linq;

namespace Lively.Helpers
{
    public sealed class WallpaperAudioSources(HashSet<int> players, HashSet<int> browserHosts)
    {
        public bool HasBrowserHosts => browserHosts.Count > 0;

        public bool HasExternalAudio(IEnumerable<int> audibleProcesses, IReadOnlyDictionary<int, int> browserParents)
        {
            return audibleProcesses.Any(pid => !players.Contains(pid) && !browserHosts.Contains(pid) && !IsBrowserAudio(pid, browserParents));
        }

        private bool IsBrowserAudio(int pid, IReadOnlyDictionary<int, int> parents)
        {
            // Only follow known browser processes, and bound the walk even for a stale snapshot.
            for (int i = 0; i < parents.Count && parents.TryGetValue(pid, out pid); i++)
            {
                if (browserHosts.Contains(pid))
                    return true;
            }
            return false;
        }
    }
}
