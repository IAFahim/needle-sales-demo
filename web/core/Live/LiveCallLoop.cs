#nullable enable
using System.Threading.Channels;

namespace SalesLive;

public sealed class LiveCallLoop
{
    readonly Channel<LiveInput> inputs = Channel.CreateUnbounded<LiveInput>(new UnboundedChannelOptions { SingleReader = true });
    readonly TimeProvider time;
    readonly LiveCall call;
    readonly Func<LiveOutput, ValueTask> sink;
    long started;
    ITimer? timer;

    public LiveCallLoop(LiveCall call, TimeProvider time, Func<LiveOutput, ValueTask> sink)
    {
        this.call = call;
        this.time = time;
        this.sink = sink;
    }

    public LiveCall Call => call;

    public bool Post(LiveInput input) => inputs.Writer.TryWrite(input);

    public void Complete() => inputs.Writer.TryComplete();

    long Now() => (long)time.GetElapsedTime(started).TotalMilliseconds;

    public async Task<LiveOutcome> RunAsync(CancellationToken cancel)
    {
        started = time.GetTimestamp();
        timer = time.CreateTimer(static state => ((Channel<LiveInput>)state!).Writer.TryWrite(LiveInput.Tick), inputs,
            Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        try
        {
            await Send(call.Start());
            Arm();
            while (!call.Ended && await inputs.Reader.WaitToReadAsync(cancel))
            {
                while (!call.Ended && inputs.Reader.TryRead(out var input))
                    await Send(call.Apply(input, Now()));
                Arm();
            }
            if (!call.Ended) await Send(call.Apply(LiveInput.Closed(Machines.LineSignal.LineDropped), Now()));
            return call.Outcome;
        }
        finally
        {
            inputs.Writer.TryComplete();
            await timer.DisposeAsync();
        }
    }

    async ValueTask Send(IReadOnlyList<LiveOutput> outputs)
    {
        foreach (var output in outputs) await sink(output);
    }

    void Arm()
    {
        if (call.NextWakeMs is not long next)
        {
            timer!.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            return;
        }
        long due = Math.Max(1, next - Now());
        timer!.Change(TimeSpan.FromMilliseconds(due), Timeout.InfiniteTimeSpan);
    }
}
