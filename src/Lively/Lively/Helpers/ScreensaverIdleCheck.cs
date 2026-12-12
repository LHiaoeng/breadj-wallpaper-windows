using System;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Helpers
{
    public sealed class ScreensaverIdleCheck(Func<bool> canStartAutomatically, Func<Task<bool>> isMediaPlaying,
        Func<bool> hasExternalAudio, Action<Exception> logAudioFailure, Func<Task> start)
    {
        private int checking;

        public async Task RunAsync()
        {
            if (Interlocked.Exchange(ref checking, 1) != 0)
                return;

            try
            {
                if (await CanFinishTransitionAsync())
                    await start();
            }
            finally
            {
                Volatile.Write(ref checking, 0);
            }
        }

        public async Task<bool> CanFinishTransitionAsync()
        {
            if (!canStartAutomatically() || await isMediaPlaying() || !canStartAutomatically())
                return false;

            try
            {
                if (hasExternalAudio())
                    return false;
            }
            catch (Exception ex)
            {
                logAudioFailure(ex);
            }

            return canStartAutomatically();
        }
    }
}
