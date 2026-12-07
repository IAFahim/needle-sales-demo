using System;

namespace Machines
{
    public sealed class OfflineSalesPath
    {
        public enum Stage { NoSale, Identity, Qualification, Suitability, Quote, ReadBack, Decision, SimulatedRequest, Declined, Stopped, Cancelled, HumanReview }
        public enum IdentityResult { Unknown, IndependentlyVerified, Mismatch, AuthorityClaim, SpeakerChanged }
        public enum QualificationResult { Unknown, VerifiedRecordsComplete, NotQualified }
        public enum FitResult { Unknown, Suitable, NotSuitable, RoofFirst, ManualReview }
        public enum Signal { Unclear, Affirm, Decline, Stop, Cancel, Human, EarlyCommit, SpeakerChanged, Distress, Driving }
        public enum QuoteSource { Unknown, Caller, UnverifiedTable, VerifiedCalculatorAndPolicy }
        public enum Delivery { Unknown, Interrupted, LocalOnly, FarEndComplete }
        public enum SpeechForm { Unknown, Direct, Conditional, Reported, Rising, Overlap, Driving, ConflictingSafetySignal }

        public sealed class TurnKey
        {
            internal readonly OfflineSalesPath Owner;
            internal TurnKey(OfflineSalesPath owner) { Owner = owner; }
        }

        public sealed record FixtureQuote(string PolicyId, string TermsId, QuoteSource Source, DateTimeOffset ValidUntil);
        public Stage Current { get; private set; }
        public TurnKey Prompt { get; private set; }
        public bool AskedAgain { get; private set; }

        readonly Func<DateTimeOffset> now;
        FixtureQuote quote;

        public OfflineSalesPath(bool disclosuresDelivered, Func<DateTimeOffset> clock = null)
        {
            now = clock ?? (() => DateTimeOffset.UtcNow);
            Move(disclosuresDelivered ? Stage.Identity : Stage.NoSale);
        }

        void Move(Stage stage)
        {
            Current = stage;
            AskedAgain = false;
            Prompt = new TurnKey(this);
            if (!Active) quote = null;
        }

        public bool Active => Current >= Stage.Identity && Current <= Stage.Decision;

        void Retry()
        {
            if (AskedAgain) Move(Stage.HumanReview);
            else
            {
                AskedAgain = true;
                Prompt = new TurnKey(this);
            }
        }

        bool Ready(TurnKey key, Stage stage) => ReferenceEquals(Prompt, key) && Current == stage;

        public void Identity(TurnKey key, IdentityResult result)
        {
            if (!Ready(key, Stage.Identity)) return;
            if (result == IdentityResult.IndependentlyVerified) Move(Stage.Qualification);
            else if (result == IdentityResult.Unknown) Retry();
            else Move(Stage.HumanReview);
        }

        public void Qualify(TurnKey key, QualificationResult result)
        {
            if (!Ready(key, Stage.Qualification)) return;
            if (result == QualificationResult.VerifiedRecordsComplete) Move(Stage.Suitability);
            else if (result == QualificationResult.NotQualified) Move(Stage.NoSale);
            else Retry();
        }

        public void Suitability(TurnKey key, FitResult result)
        {
            if (!Ready(key, Stage.Suitability)) return;
            if (result == FitResult.Suitable) Move(Stage.Quote);
            else if (result == FitResult.NotSuitable || result == FitResult.RoofFirst) Move(Stage.NoSale);
            else if (result == FitResult.ManualReview) Move(Stage.HumanReview);
            else Retry();
        }

        public void Offer(TurnKey key, FixtureQuote fixture)
        {
            if (!Ready(key, Stage.Quote)) return;
            if (fixture == null || fixture.Source != QuoteSource.VerifiedCalculatorAndPolicy ||
                string.IsNullOrWhiteSpace(fixture.PolicyId) || string.IsNullOrWhiteSpace(fixture.TermsId) ||
                fixture.ValidUntil <= now())
            {
                Retry();
                return;
            }
            quote = fixture;
            Move(Stage.ReadBack);
        }

        public void ReadBack(TurnKey key, FixtureQuote fixture, Delivery delivery)
        {
            if (!Ready(key, Stage.ReadBack)) return;
            if (quote.ValidUntil <= now()) { Move(Stage.NoSale); return; }
            if (!ReferenceEquals(quote, fixture) || delivery != Delivery.FarEndComplete) Retry();
            else Move(Stage.Decision);
        }

        public void HangUp()
        {
            if (Active || Current == Stage.SimulatedRequest) Move(Stage.NoSale);
        }

        public void Hear(TurnKey key, Signal signal, bool final, string transcript = "", SpeechForm form = SpeechForm.Unknown)
        {
            if (!final || key?.Owner != this || Current == Stage.Stopped) return;
            if (signal == Signal.Stop) { Move(Stage.Stopped); return; }
            if (signal == Signal.Cancel) { Move(Stage.Cancelled); return; }
            if (signal == Signal.Decline)
            {
                if (Active || Current == Stage.SimulatedRequest) Move(Stage.Declined);
                return;
            }
            if (!Active && Current != Stage.SimulatedRequest) return;
            if (signal == Signal.Human || signal == Signal.SpeakerChanged) { Move(Stage.HumanReview); return; }
            if (signal == Signal.Distress || signal == Signal.Driving || form == SpeechForm.Driving) { Move(Stage.NoSale); return; }
            if (!ReferenceEquals(Prompt, key) || !Active) return;
            if (signal == Signal.EarlyCommit) { Move(Stage.HumanReview); return; }
            if (Current == Stage.Decision && quote.ValidUntil <= now()) { Move(Stage.NoSale); return; }
            if (Current == Stage.Decision && signal == Signal.Affirm && form == SpeechForm.Direct &&
                string.Equals(transcript?.Trim(), "yes", StringComparison.OrdinalIgnoreCase))
                Move(Stage.SimulatedRequest);
            else Retry();
        }
    }

}
