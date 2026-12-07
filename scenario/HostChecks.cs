using SalesVoice;

namespace SalesScenario;

public static class HostChecks
{
    public static int Run()
    {
        int count = 0;
        void Check(bool condition, string name)
        {
            if (!condition) throw new InvalidOperationException("Host check failed: " + name);
            ++count;
        }

        foreach (string start in ScenarioHost.Starts)
        for (int bits = 0; bits < 8; ++bits)
        {
            bool admt = (bits & 1) != 0, inbound = (bits & 2) != 0, voicemail = (bits & 4) != 0;
            var host = new ScenarioHost(start, admt, inbound, voicemail);
            var replay = new ScenarioHost("Pickup", admt, inbound, voicemail);
            foreach (var step in host.SeedTrace)
            {
                Check(replay.Snapshot() == step.Before, "seed before " + start);
                replay.Event(step.Event);
                Check(replay.Snapshot() == step.After, "seed after " + start);
            }
            var s = host.Snapshot();
            string stage = start switch
            {
                "Pickup" or "Disclosures" => start,
                "Stopped" or "Closing" => "Closing",
                "Ended" or "Declined" or "Cancelled" or "NoSale" => "Ended",
                _ => "ConsentBoundary"
            };
            string path = start switch
            {
                "Pickup" or "Disclosures" or "Ended" or "Stopped" or "Closing" => null,
                "ConsentBoundary" => "Identity",
                _ => start
            };
            Check(s.Stage == stage && s.Path == path && s == replay.Snapshot(), "seed stage and path " + start);
            if (path != null) Check(s.PreambleComplete && s.SegmentIndex == (admt ? 7 : 6), "delivery before " + path);
            if (start == "Stopped") Check(s.StopRequested && !s.CallBack, "callback suppressed");
        }

        for (int n = 6; n <= 7; ++n)
        for (int k = 0; k < n; ++k)
        {
            var host = new ScenarioHost("Disclosures", admtRequired: n == 7);
            for (int i = 0; i < k; ++i) host.Event("PlaybackDone");
            long stale = host.Snapshot().PlaybackToken;
            host.Event("BargeIn");
            Check(host.Snapshot().PlaybackToken == 0, "barge invalidates");
            host.Event("CallerDone");
            var resumed = host.Snapshot();
            Check(resumed.PlaybackToken > stale, "fresh receipt");
            host.Event("PlaybackDone", stale);
            Check(host.Snapshot() == resumed, "stale receipt ignored");
            host.Event("PlaybackDone", resumed.PlaybackToken);
            var advanced = host.Snapshot();
            host.Event("PlaybackDone", resumed.PlaybackToken);
            Check(advanced == host.Snapshot() && advanced.SegmentIndex == k + 1 &&
                advanced.PreambleComplete == (k == n - 1), "one advance per delivery");
        }

        var late = new ScenarioHost();
        for (int i = 0; i < 3; ++i) late.Event("SilenceTick");
        Check(late.Snapshot().CallBack, "callback exists before late suppression");
        late.Event("HangUp");
        late.Hear(new(VoiceEvent.Stop, "direct_stop"));
        Check(late.Snapshot().StopRequested && !late.Snapshot().CallBack && late.Snapshot().Stage == "Ended", "late suppression");
        var person = new ScenarioHost("Decision");
        var pending = person.Snapshot();
        person.Hear(new(VoiceEvent.IdentityQuestion, "exact_identity_question"));
        Check(person.Snapshot() == pending with { LastReply = "No, I'm an automated assistant, not a human." }, "honest identity preserves prompt");
        person.Hear(new(VoiceEvent.Acknowledge, "local"));
        Check(person.Snapshot().Path == "Decision", "acknowledgment is not assent");
        person.Event("FixtureDirectYes");
        Check(person.Snapshot().Path == "SimulatedRequest", "synthetic assent only");
        person.Event("Stop");
        person.Event("FixtureReadBackComplete");
        person.Event("FixtureDirectYes");
        Check(person.Snapshot().Path == "Stopped" && !person.Snapshot().CallBack, "no resurrection after stop");
        foreach (string start in ScenarioHost.Starts)
        foreach (var test in new[]
        {
            (new VoiceDecision(VoiceEvent.Unclear, "ambiguous_context"), "ManualReview"),
            (new VoiceDecision(VoiceEvent.Human, "global"), "ManualReview"),
            (new VoiceDecision(VoiceEvent.Decline, "local"), "Declined"),
            (new VoiceDecision(VoiceEvent.Cancel, "global"), "Cancelled"),
            (new VoiceDecision(VoiceEvent.Stop, "direct_stop"), "Stopped")
        })
        {
            var host = new ScenarioHost(start);
            var before = host.Snapshot();
            host.Hear(test.Item1);
            var after = host.Snapshot();
            bool voiceOpen = before.Stage is not ("Ended" or "Closing") && before.Disposition == "None";
            if (voiceOpen || test.Item1.Event == VoiceEvent.Stop)
                Check(after.Disposition == test.Item2, "terminal disposition " + start + "/" + test.Item2);
            if (after.Disposition is "Stopped" or "Declined" or "Cancelled" or "ManualReview")
            {
                Check(!after.CallBack, "no terminal callback " + start + "/" + test.Item2);
                host.Event("SilenceTick");
                host.Event("PersonSpeaks");
                host.Event("CallerDone");
                Check(!host.Snapshot().CallBack, "no callback revival " + start + "/" + test.Item2);
            }
        }
        return count;
    }
}
