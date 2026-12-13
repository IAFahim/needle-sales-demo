using System.Text.Json;

namespace SalesVoice.Experiment
{
    public sealed class Calibration
    {
        readonly Dictionary<string, double> floors;
        public double? ReviewFloor { get; }

        Calibration(Dictionary<string, double> floors, double? reviewFloor)
        {
            this.floors = floors;
            ReviewFloor = reviewFloor;
        }

        public double Floor(VoiceProposal proposal, double fallback) =>
            proposal.Name != null && floors.TryGetValue(proposal.Name, out double floor) ? floor : fallback;

        public static Calibration Load(string path)
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            var floors = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (var entry in doc.RootElement.GetProperty("floors").EnumerateObject())
                floors.Add(entry.Name, ReadFloor(entry.Value));
            var review = doc.RootElement.GetProperty("reviewFloor");
            return new Calibration(floors, review.ValueKind == JsonValueKind.Null ? null : ReadFloor(review));
        }

        static double ReadFloor(JsonElement value)
        {
            double floor = value.GetDouble();
            if (!double.IsFinite(floor) || floor < 0 || floor > 1.01)
                throw new InvalidDataException("Calibration floor must be between 0 and 1.01.");
            return floor;
        }
    }
}
