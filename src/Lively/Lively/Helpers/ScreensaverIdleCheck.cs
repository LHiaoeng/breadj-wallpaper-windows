using System;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Helpers
{
    public sealed class ScreensaverIdleCheck(Func<bool> isIdle, Func<Task<bool>> isMediaPlaying,
        Func<bool> hasExternalAudio, Action<Exception> logAudioFailure, Func<Task> start)
    {
        private int checking;

        public async Task RunAsync()
        {
            if (Interlocked.Exchange(ref checking, 1) != 0)
                return;

            try
            {
                if (!isIdle() || await isMediaPlaying())
                    return;

                try
                {
                    if (hasExternalAudio())
                        return;
                }
                catch (Exception ex)
                {
                    logAudioFailure(ex);
                }

                if (isIdle())
                    await start();
            }
            finally
            {
                Volatile.Write(ref checking, 0);
            }
        }
    }
}
