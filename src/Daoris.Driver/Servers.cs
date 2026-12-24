namespace Daoris.Driver;

/// <summary>The tool servers of a setup (note 117) start beside an opened session. Its first turn waits a while for the slow ones. One still starting after
/// that joins when it is ready, as it would for the person.</summary>
public abstract partial class StreamRun
{
    static readonly TimeSpan ServersTake = TimeSpan.FromSeconds(10), ServersAsked = TimeSpan.FromMilliseconds(250);
    long? serversSince;

    /// <summary>Asks the program about them again in a moment. False once they had their time.</summary>
    protected bool AskAgain(Action ask)
    {
        serversSince ??= clock.GetTimestamp();
        if (clock.GetElapsedTime(serversSince.Value) >= ServersTake) return false;
        OpeningCheck = Task.WhenAll(OpeningCheck, Later());
        return true;

        async Task Later()
        {
            try
            {
                await Task.Delay(ServersAsked, clock, Stopping).ConfigureAwait(false);
                await Call(Stopping, ask).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }
        }
    }
}
