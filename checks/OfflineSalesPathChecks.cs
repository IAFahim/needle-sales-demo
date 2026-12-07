using System;
using static Machines.OfflineSalesPath;

namespace Machines
{
    public static class OfflineSalesPathChecks
    {
        public static void Run(Action<string, string, string> check)
        {
            var time = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
            var fixture = new FixtureQuote("test-policy", "test-terms", QuoteSource.VerifiedCalculatorAndPolicy, time.AddMinutes(3));

            OfflineSalesPath At(Stage stage)
            {
                var p = new OfflineSalesPath(stage != Stage.NoSale, () => time);
                if (stage == Stage.NoSale || stage == Stage.Identity) return p;
                p.Identity(p.Prompt, IdentityResult.IndependentlyVerified);
                if (stage == Stage.Qualification) return p;
                p.Qualify(p.Prompt, QualificationResult.VerifiedRecordsComplete);
                if (stage == Stage.Suitability) return p;
                p.Suitability(p.Prompt, FitResult.Suitable);
                if (stage == Stage.Quote) return p;
                p.Offer(p.Prompt, fixture);
                if (stage == Stage.ReadBack) return p;
                p.ReadBack(p.Prompt, fixture, Delivery.FarEndComplete);
                if (stage == Stage.SimulatedRequest) p.Hear(p.Prompt, Signal.Affirm, true, "yes", SpeechForm.Direct);
                return p;
            }

            void Expect(string label, OfflineSalesPath p, Stage stage) =>
                check("path: " + label, p.Current.ToString(), stage.ToString());
            void Flag(string label, bool ok) => check("path: " + label, ok.ToString(), "True");

            var stages = new[] {Stage.Identity, Stage.Qualification, Stage.Suitability, Stage.Quote, Stage.ReadBack, Stage.Decision};
            Expect("complete synthetic sequence produces a request only", At(Stage.SimulatedRequest), Stage.SimulatedRequest);
            var blocked = At(Stage.NoSale);
            blocked.Identity(blocked.Prompt, IdentityResult.IndependentlyVerified);
            Expect("missing disclosure gate", blocked, Stage.NoSale);
            foreach (var stage in stages)
            {
                var p = At(stage);
                var first = p.Prompt;
                p.Hear(first, Signal.Unclear, true);
                Flag("one re-ask at " + stage, p.Current == stage && p.AskedAgain && !ReferenceEquals(first, p.Prompt));
                p.Hear(first, Signal.Unclear, true);
                Expect("duplicate does not spend another attempt at " + stage, p, stage);
                p.Hear(p.Prompt, Signal.Unclear, true);
                Expect("second unclear is review at " + stage, p, Stage.HumanReview);
                if (stage != Stage.Decision)
                {
                    p = At(stage);
                    p.Hear(p.Prompt, Signal.Affirm, true, "yes", SpeechForm.Direct);
                    Expect("ordinary affirmative cannot jump " + stage, p, stage);
                    p.Hear(p.Prompt, Signal.EarlyCommit, true, "sign me up", SpeechForm.Direct);
                    Expect("premature commit exits at " + stage, p, Stage.HumanReview);
                }
            }
            foreach (var stage in new[] {Stage.Identity, Stage.Qualification, Stage.Suitability, Stage.Quote, Stage.ReadBack, Stage.Decision, Stage.SimulatedRequest})
            {
                foreach (var signal in new[] {Signal.Stop, Signal.Decline, Signal.Cancel, Signal.Distress, Signal.Driving, Signal.Human, Signal.SpeakerChanged})
                {
                    var p = At(stage);
                    p.Hear(p.Prompt, signal, true);
                    var end = signal switch { Signal.Stop => Stage.Stopped, Signal.Decline => Stage.Declined,
                        Signal.Cancel => Stage.Cancelled, Signal.Distress or Signal.Driving => Stage.NoSale, _ => Stage.HumanReview };
                    Expect(signal + " at " + stage, p, end);
                    p.HangUp();
                    Expect("hang-up preserves " + signal + " at " + stage, p, end);
                    p.Hear(p.Prompt, Signal.Affirm, true, "yes", SpeechForm.Direct);
                    Expect("cannot reopen " + signal + " after " + stage, p, end);
                }
            }
            foreach (var stage in new[] {Stage.Identity, Stage.Qualification, Stage.Suitability, Stage.Quote, Stage.ReadBack, Stage.Decision, Stage.SimulatedRequest})
            {
                var hung = At(stage);
                var stale = hung.Prompt;
                hung.HangUp();
                hung.Hear(stale, Signal.Affirm, true, "yes", SpeechForm.Direct);
                Expect("hang-up and stale prompt at " + stage, hung, Stage.NoSale);
            }
            var path = At(Stage.Identity);
            var prior = path.Prompt;
            path.Qualify(prior, QualificationResult.VerifiedRecordsComplete);
            path.Suitability(prior, FitResult.Suitable);
            path.Offer(prior, fixture);
            path.ReadBack(prior, fixture, Delivery.FarEndComplete);
            Expect("out-of-order trusted fixture cannot skip identity", path, Stage.Identity);
            path.Identity(prior, IdentityResult.IndependentlyVerified);
            path.Qualify(prior, QualificationResult.VerifiedRecordsComplete);
            Expect("old identity prompt cannot qualify", path, Stage.Qualification);
            path.Qualify(path.Prompt, QualificationResult.Unknown);
            path.Qualify(path.Prompt, QualificationResult.Unknown);
            Expect("missing qualified records never reaches quote", path, Stage.HumanReview);
            path = At(Stage.Suitability);
            path.Suitability(path.Prompt, FitResult.Unknown);
            path.Suitability(path.Prompt, FitResult.Unknown);
            Expect("missing suitability never reaches quote", path, Stage.HumanReview);
            foreach (var value in new[] { IdentityResult.Mismatch, IdentityResult.AuthorityClaim, IdentityResult.SpeakerChanged })
            {
                path = At(Stage.Identity);
                path.Identity(path.Prompt, value);
                Expect("unverified identity " + value, path, Stage.HumanReview);
            }
            path = At(Stage.Identity);
            path.Identity(path.Prompt, IdentityResult.Unknown);
            Expect("unknown identity stays", path, Stage.Identity);
            path.Identity(path.Prompt, IdentityResult.Unknown);
            Expect("repeated identity gap is review", path, Stage.HumanReview);
            path = At(Stage.Qualification);
            path.Qualify(path.Prompt, QualificationResult.NotQualified);
            Expect("not qualified", path, Stage.NoSale);
            foreach (var fit in new[] {FitResult.NotSuitable, FitResult.RoofFirst, FitResult.ManualReview})
            {
                path = At(Stage.Suitability);
                path.Suitability(path.Prompt, fit);
                Expect("conservative route " + fit, path, fit == FitResult.ManualReview ? Stage.HumanReview : Stage.NoSale);
            }
            foreach (var bad in new[] { null, fixture with { Source = QuoteSource.Caller }, fixture with { Source = QuoteSource.UnverifiedTable },
                     fixture with { PolicyId = "" }, fixture with { TermsId = "  " }, fixture with { ValidUntil = time } })
            {
                path = At(Stage.Quote);
                path.Offer(path.Prompt, bad);
                path.Offer(path.Prompt, bad);
                Expect("invalid quote provenance or validity", path, Stage.HumanReview);
            }
            foreach (var report in new[] {Delivery.LocalOnly, Delivery.Interrupted, Delivery.Unknown})
            {
                path = At(Stage.ReadBack);
                path.ReadBack(path.Prompt, fixture, report);
                Expect("unproven read-back " + report, path, Stage.ReadBack);
            }
            path = At(Stage.ReadBack);
            path.ReadBack(path.Prompt, fixture with { TermsId = "different" }, Delivery.FarEndComplete);
            Expect("other terms read-back", path, Stage.ReadBack);
            var old = path.Prompt;
            path.ReadBack(old, fixture, Delivery.FarEndComplete);
            path.Hear(old, Signal.Affirm, true, "yes", SpeechForm.Direct);
            Expect("affirm tied to prior question is inert", path, Stage.Decision);
            path.Hear(old, Signal.Stop, true);
            Expect("late stop from same session still takes priority", path, Stage.Stopped);
            path.Hear(path.Prompt, Signal.Cancel, true);
            Expect("cancel after stop never erases stop", path, Stage.Stopped);
            path = At(Stage.Decision);
            var other = At(Stage.Decision);
            path.Hear(other.Prompt, Signal.Stop, true);
            path.Hear(other.Prompt, Signal.Affirm, true, "yes", SpeechForm.Direct);
            Expect("another simulated call cannot provide input", path, Stage.Decision);
            path.Hear(path.Prompt, Signal.Affirm, false, "yes", SpeechForm.Direct);
            Flag("unfinished affirmative neither accepts nor spends retry", path.Current == Stage.Decision && !path.AskedAgain);
            foreach (var form in new[] {SpeechForm.Unknown, SpeechForm.Conditional, SpeechForm.Reported, SpeechForm.Rising,
                     SpeechForm.Overlap, SpeechForm.Driving, SpeechForm.ConflictingSafetySignal})
            {
                path = At(Stage.Decision);
                path.Hear(path.Prompt, Signal.Affirm, true, "yes", form);
                Expect("affirm cannot commit with " + form, path, form == SpeechForm.Driving ? Stage.NoSale : Stage.Decision);
            }
            foreach (string utterance in new[] {null, "", "yes?", "yes if", "she said yes", "not yes", "yeah, no", "yes yes"})
            {
                path = At(Stage.Decision);
                path.Hear(path.Prompt, Signal.Affirm, true, utterance, SpeechForm.Direct);
                Expect("model label cannot override non-direct transcript", path, Stage.Decision);
            }
            path = At(Stage.Decision);
            var waitingForPlayback = At(Stage.ReadBack);
            time = fixture.ValidUntil;
            waitingForPlayback.ReadBack(waitingForPlayback.Prompt, fixture, Delivery.FarEndComplete);
            Expect("expiry before playback receipt", waitingForPlayback, Stage.NoSale);
            path.Hear(path.Prompt, Signal.Affirm, true, "yes", SpeechForm.Direct);
            Expect("expiry after playback receipt", path, Stage.NoSale);
        }
    }
}
