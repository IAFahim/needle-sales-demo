#nullable enable
using System.Threading.Channels;
using Machines;

namespace SalesLive;

public interface ILiveEarSession : IDisposable
{
    Task RunAsync(CancellationToken cancel);
    Task SendAsync(EarCommand command, CancellationToken cancel);
}

public sealed class VoiceCallActor(LiveCall call, TurnManager ear, TimeProvider clock,
    Func<int, Action<EarEvent>, ILiveEarSession> open, Func<LiveOutput, ValueTask> liveSink, Func<EarCommand, ValueTask> earSink)
{
    readonly record struct Sent(int Session);
    sealed class Lane(int id, ILiveEarSession client)
    {
        public readonly int Id = id;
        public readonly ILiveEarSession Client = client;
        public readonly CancellationTokenSource Stop = new();
        public readonly Queue<(EarCommand Command, long At)> Queue = new();
        public Task Reader = Task.CompletedTask, Sender = Task.CompletedTask;
        public long ReportedAge = -1;
    }

    readonly Channel<object> inbox = Channel.CreateBounded<object>(new BoundedChannelOptions(256) { SingleReader = true });
    readonly Dictionary<int, Lane> lanes = new();
    long origin, playing;
    int running, finished;

    public bool Post(AudioFrame frame) => frame.Pcm?.Length == ear.FrameBytes &&
        Enqueue(frame with { Pcm = (byte[])frame.Pcm.Clone() });
    public bool Post(LiveInput input) => input.Kind is InputKind.Receipt or InputKind.Line && Enqueue(input);
    public void Complete() => Finish(1);

    void Finish(int state)
    {
        if (Interlocked.CompareExchange(ref finished, state, 0) == 0) inbox.Writer.TryComplete();
    }

    bool Enqueue(object value)
    {
        if (inbox.Writer.TryWrite(value)) return true;
        Finish(2);
        return false;
    }

    long Now => (long)clock.GetElapsedTime(origin).TotalMilliseconds;

    public async Task<LiveOutcome> RunAsync(CancellationToken cancel)
    {
        if (Interlocked.Exchange(ref running, 1) != 0) throw new InvalidOperationException("Actor already started");
        origin = clock.GetTimestamp();
        using var timer = clock.CreateTimer(_ => Enqueue(LiveInput.Tick), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        try
        {
            await Output(call.Start(), 0);
            await Dispatch(ear.Start(0), 0);
            while (!call.Ended && Volatile.Read(ref finished) != 2)
            {
                cancel.ThrowIfCancellationRequested();
                long now = Now;
                long deadline = Math.Min(ear.NextWakeMs ?? long.MaxValue, call.NextWakeMs ?? long.MaxValue);
                if (lanes.TryGetValue(ear.Session, out var active) && active.Queue.Count != 0)
                    deadline = Math.Min(deadline, now + 50);
                timer.Change(deadline == long.MaxValue ? Timeout.InfiniteTimeSpan : TimeSpan.FromMilliseconds(Math.Max(1, deadline - now)), Timeout.InfiniteTimeSpan);
                if (!await inbox.Reader.WaitToReadAsync(cancel) || !inbox.Reader.TryRead(out var item)) break;
                now = Now;
                await Age(now);
                if (call.NextWakeMs <= now) await Output(call.Apply(LiveInput.Tick, now), now);
                if (call.Ended || Volatile.Read(ref finished) == 2) break;
                if (ear.NextWakeMs <= now) await Dispatch(ear.Tick(now), now);
                switch (item)
                {
                    case AudioFrame f:
                        await Dispatch(ear.Frame(f, now), now);
                        break;
                    case LiveInput input when input.Kind != InputKind.Tick:
                        if (input.Kind == InputKind.Receipt && playing == input.Token) ClearPlayback(now);
                        await Output(call.Apply(input, now), now);
                        break;
                    case EarEvent e when lanes.ContainsKey(e.Session):
                        if (e.Kind == EarEventKind.Closed) await Retire(e.Session);
                        await Dispatch(ear.Heard(e, now), now);
                        break;
                    case Sent sent when lanes.TryGetValue(sent.Session, out var lane):
                        lane.Queue.Dequeue();
                        SendNext(lane);
                        await Age(now);
                        break;
                }
            }
            if (!call.Ended) await Output(call.Apply(LiveInput.Closed(LineSignal.LineDropped), Now), Now);
            return call.Outcome;
        }
        finally
        {
            Complete();
            foreach (int id in lanes.Keys.ToArray()) await Retire(id);
        }
    }

    async ValueTask Age(long now)
    {
        if (lanes.TryGetValue(ear.Session, out var lane))
        {
            long age = lane.Queue.TryPeek(out var first) ? Math.Max(0, now - first.At) : 0;
            if (lane.ReportedAge == age) return;
            lane.ReportedAge = age;
            await Dispatch(ear.Heard(new EarEvent(lane.Id, EarEventKind.QueueAge, Ms: age), now), now);
        }
    }

    void ClearPlayback(long now)
    {
        playing = 0;
        ear.Playback(null, now);
    }

    async ValueTask Output(IReadOnlyList<LiveOutput> outputs, long now)
    {
        foreach (var o in outputs)
        {
            if (o.Kind == OutputKind.Play)
            {
                playing = o.Token;
                ear.Playback(new PlayingPrompt(o.Token, o.Prompt!, o.BargeIn, o.Text!), now);
            }
            else if (o.Kind == OutputKind.Stop && playing == o.Token || o.Kind == OutputKind.Ended) ClearPlayback(now);
            await liveSink(o);
        }
    }

    async ValueTask Dispatch(IReadOnlyList<EarCommand> commands, long now)
    {
        foreach (var c in commands)
        {
            switch (c.Kind)
            {
                case EarCommandKind.Open:
                    var next = new Lane(c.Session, open(c.Session, e => Enqueue(e)));
                    lanes.Add(c.Session, next);
                    next.Reader = Receive(next);
                    break;
                case EarCommandKind.Close:
                    await Retire(c.Session);
                    break;
                case EarCommandKind.Audio:
                case EarCommandKind.StreamEnd:
                    if (!lanes.TryGetValue(c.Session, out var lane)) break;
                    if (lane.Queue.Count >= ear.MaxPendingSends)
                    {
                        Finish(2);
                        return;
                    }
                    lane.Queue.Enqueue((c, now));
                    if (lane.Queue.Count == 1) SendNext(lane);
                    break;
                case EarCommandKind.Call:
                    await Output(call.Apply(c.Input!, now), now);
                    break;
                default:
                    await earSink(c);
                    break;
            }
        }
    }

    async Task Receive(Lane lane)
    {
        try { await lane.Client.RunAsync(lane.Stop.Token); }
        catch (Exception)
        {
            if (!lane.Stop.IsCancellationRequested) Enqueue(new EarEvent(lane.Id, EarEventKind.Closed));
        }
    }

    void SendNext(Lane lane)
    {
        if (lane.Queue.TryPeek(out var first)) lane.Sender = Send(lane, first.Command);
    }

    async Task Send(Lane lane, EarCommand command)
    {
        try
        {
            await lane.Client.SendAsync(command, lane.Stop.Token);
            if (!lane.Stop.IsCancellationRequested) Enqueue(new Sent(lane.Id));
        }
        catch (Exception)
        {
            if (!lane.Stop.IsCancellationRequested) Enqueue(new EarEvent(lane.Id, EarEventKind.Closed));
        }
    }

    async Task Retire(int id)
    {
        if (!lanes.Remove(id, out var lane)) return;
        lane.Stop.Cancel();
        lane.Client.Dispose();
        try { await Task.WhenAll(lane.Reader, lane.Sender); }
        finally { lane.Stop.Dispose(); }
    }
}
