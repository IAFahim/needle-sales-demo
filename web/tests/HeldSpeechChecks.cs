using SalesVoice;

namespace SalesLive.Tests;

static class HeldSpeechChecks
{
    static EarRig Pause(bool interim = false, int maxTurnMs = 30000)
    {
        var r = new EarRig(new EarOptions { MaxTurnMs = maxTurnMs });
        r.Frames(30, true, 3000);
        if (interim) r.Event(EarEventKind.Interim, "First words.");
        r.Frames(15, false);
        r.Frames(50, true, 7000);
        return r;
    }

    static void Ack(EarRig r, int session)
    {
        var end = r.Of(EarCommandKind.StreamEnd).LastOrDefault(c => c.Session == session);
        if (end != null && end.Token != 0) r.Event(EarEventKind.StreamEndSent, session:session, token:end.Token);
    }

    static int TailFrames(EarRig r, int session)
    {
        int n = 0;
        foreach (var c in r.Of(EarCommandKind.Audio).Where(c => c.Session == session))
            for (int i = 0; i < c.Pcm!.Length; i += 640)
                if (BitConverter.ToInt16(c.Pcm, i + 16) > 5000) n++;
        return n;
    }

    static bool Hold(EarRig r) => r.Ear.Dead && r.Log.Count(c =>
        c.Kind == EarCommandKind.AbortForReview && c.Text == "held_speech_lost") == 1 && !r.Turns.Any(t => !t.HasWords);

    public static void Run()
    {
        var a = Pause();
        Check.That("H.1 resumed voice is withheld until the first final", TailFrames(a,1).ToString(),"0");
        a.Event(EarEventKind.Final, "First words.");
        a.Frames(25,false);
        Check.That("H.2 an on-time final releases each held frame once on the same lane", TailFrames(a,1).ToString(),"50");

        static EarRig Replay()
        {
            var r=Pause();
            r.Frames(25,false);
            r.Event(EarEventKind.Ready,session:2);
            Ack(r,2);
            return r;
        }
        var b=Replay();
        Check.True("H.3 50 resumed frames replay exactly once on the replacement, not the old lane", TailFrames(b,2)==50 && TailFrames(b,1)==0 && b.AudioFrames(2)==120);
        Check.True("H.4 the incomplete turn did not already commit as silence", b.Turns.Count==0);
        b.Event(EarEventKind.Final,"Call me tomorrow.",session:1);
        Check.True("H.5 ordinary old final cannot caption resumed speech", !b.Of(EarCommandKind.Caption).Any(c=>c.Text=="Call me tomorrow."));
        b.Event(EarEventKind.Final,"Stop calling me.",session:2);
        b.Frames(10,false);
        Check.True("H.6 only the replacement's complete opt-out commits", b.Turns.Count==1 && b.Turns[0].Decision.Event==VoiceEvent.Stop);
        var stopped=Replay();
        stopped.Event(EarEventKind.Final,"Stop calling me.",session:1);
        Check.True("H.7 a direct opt-out from the draining lane remains eligible", stopped.Turns.Count==1 && stopped.Turns[0].Decision.Event==VoiceEvent.Stop);
        var timeout=Replay();
        timeout.Frames(10,false);
        timeout.Wait(1799);
        Check.True("H.8 an incomplete replay has not become silence or review before two seconds", !timeout.Ear.Dead && timeout.Turns.Count==0);
        timeout.Wait(1);
        Check.True("H.9 an exhausted replay seals review, never a silent continuation",Hold(timeout) && timeout.Of(EarCommandKind.Open).Count()==2);
        var lost=Replay();
        lost.Event(EarEventKind.Closed,session:2);
        Check.True("H.10 a failed replacement cannot replay this speech again",Hold(lost) && lost.Of(EarCommandKind.Open).Count()==2);
        static EarRig Early(string words)
        {
            var r=Pause();
            r.Frames(25,false);
            r.Event(EarEventKind.Ready,session:2);
            r.Frames(10,false);
            r.Event(EarEventKind.Final,words,session:2);
            return r;
        }
        var early=Early("Call me tomorrow.");
        Check.True("H.14 a partial early replay final cannot caption or advance the call", Hold(early) &&
            !early.Of(EarCommandKind.Caption).Any() && early.Turns.Count==0);
        var earlyStop=Early("Stop calling me.");
        Check.True("H.15 an early direct replay Stop is preserved without enabling follow-up", Hold(earlyStop) &&
            earlyStop.Turns.Count==1 && earlyStop.Turns[0].Decision.Event==VoiceEvent.Stop);
        var limited=Pause(maxTurnMs:1000);
        limited.Frames(25,false);
        Check.True("H.11 an incomplete retained audio window seals review before any replay",Hold(limited) && limited.Of(EarCommandKind.Open).Count()==1);
        var mixed=Pause(interim:true);
        mixed.Frames(25,false);
        Check.True("H.12 late previous words plus untranscribed resumed speech cannot advance the call",Hold(mixed));
        var missing=Pause();
        missing.Frames(25,false);
        missing.Wait(2000);
        Check.True("H.13 no setup on replacement seals review by the same deadline",Hold(missing) && missing.Of(EarCommandKind.Open).Count()==2);
    }
}
