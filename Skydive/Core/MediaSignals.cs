namespace Skydive;

// WinRT may call on an arbitrary thread. Only the dispatcher evaluates deadlines
// or touches the player, artwork, timeline and the current application choice.
internal sealed class MediaSignals
{
int pending;
long next,earliest;
internal void Changed()=>Interlocked.Exchange(ref pending,1);
internal bool TryStart(long now,bool force,bool hasSession,bool subscribed)
{
if(!force&&(now<earliest||now<next&&Volatile.Read(ref pending)==0))return false;
Interlocked.Exchange(ref pending,0);
earliest=now+180;
next=now+(subscribed?(hasSession?6500:10000):(hasSession?1000:2400));
return true;
}
internal void Failed(long now)
{
Interlocked.Exchange(ref pending,0);
earliest=next=now+12000;
}
internal static Track Advance(Track track,long elapsed,double speed)
{
if(!track.Playing||elapsed<=0||!double.IsFinite(speed))return track;
double at=Math.Max(0,track.Seconds+elapsed/1000d*speed);
return track with{Seconds=track.Duration>0?Math.Min(track.Duration,at):at};
}
}
