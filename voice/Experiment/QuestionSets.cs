using System;
using System.Linq;

namespace SalesVoice.Experiment
{
    // One question the machines ask. Its Needle labels live in a design file (designs/*.json), so label sets can be compared.
    public sealed record QuestionSpec(string Id, string Line, AnswerSlot Slot)
    {
        // PR 10's own topic for this question, which its answer reader uses (cb132b7 and later).
        public AnswerTopic Topic => Id switch
        {
            "name" => AnswerTopic.Identity, "homeowner" => AnswerTopic.Homeowner, "utility" => AnswerTopic.Utility, "solar" => AnswerTopic.Solar,
            "ownership" => AnswerTopic.Ownership, "bill" => AnswerTopic.Bill, "roof_type" => AnswerTopic.RoofType, "roof_condition" => AnswerTopic.RoofCondition,
            "shade" => AnswerTopic.Shade, "bills_current" => AnswerTopic.BillsCurrent, "credit" => AnswerTopic.Credit, _ => AnswerTopic.None,
        };
    }

    public static class QuestionSets
    {
        public static readonly QuestionSpec[] All =
        {
            new("name", "Hi, is this Sam?", AnswerSlot.YesNo),
            new("homeowner", "And you're the homeowner there, correct?", AnswerSlot.YesNo),
            new("utility", "And you're still with PG&E for your electricity?", AnswerSlot.YesNo),
            new("solar", "Do you have solar on the house right now?", AnswerSlot.YesNo),
            new("ownership", "Do you own the solar panels, or are they leased?", AnswerSlot.PanelOwnership),
            new("bill", "Is your electric bill around a hundred and fifty dollars a month or more?", AnswerSlot.Dollars),
            new("roof_type", "Is your roof shingle or tile?", AnswerSlot.YesNo),
            new("roof_condition", "Is the roof in good shape, no leaks or major damage?", AnswerSlot.YesNo),
            new("shade", "Does the roof get a lot of shade from trees?", AnswerSlot.YesNo),
            new("bills_current", "Are you up to date on your PG&E bills?", AnswerSlot.YesNo),
            new("credit", "Is your credit score above six fifty?", AnswerSlot.YesNo),
        };

        public static QuestionSpec Get(string id) => All.FirstOrDefault(q => q.Id == id) ?? throw new ArgumentException("Unknown question " + id);
    }
}
