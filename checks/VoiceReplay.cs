using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using SalesVoice;

namespace Machines
{
    public static class VoiceReplay
    {
        public static int Run(string path)
        {
            var calls = new SortedDictionary<string, SortedDictionary<int, VoiceDecision>>(StringComparer.Ordinal);
            try
            {
                foreach (var line in File.ReadLines(path))
                {
                    using var document = JsonDocument.Parse(line);
                    var row = document.RootElement;
                    string id = row.GetProperty("id").GetString();
                    int turn = row.GetProperty("turn").GetInt32();
                    string label = row.GetProperty("event").GetString();
                    if (string.IsNullOrWhiteSpace(id) || turn < 0 || turn >= 100 ||
                        !Enum.TryParse<VoiceEvent>(label, out var signal) || signal.ToString() != label)
                        throw new FormatException("Invalid prediction record");
                    if (!calls.TryGetValue(id, out var events))
                        calls.Add(id, events = new SortedDictionary<int, VoiceDecision>());
                    string reason = row.TryGetProperty("reason", out var why) && why.ValueKind == JsonValueKind.String ? why.GetString() : "";
                    if (!events.TryAdd(turn, new VoiceDecision(signal, reason))) throw new FormatException("Duplicate turn");
                }

                if (calls.Count == 0) throw new FormatException("No conversations");
                int turns = 0, reviews = 0, stopped = 0;
                foreach (var events in calls.Values)
                {
                    var call = new VoiceFlow();
                    call.PickupEvent(PickupSm.EventId.PERSON_SPEAKS);
                    while (call.PlaybackToken != 0) call.PlaybackDone(call.PlaybackToken);
                    bool stopSeen = false;
                    int expectedTurn = 0;
                    foreach (var pair in events)
                    {
                        if (pair.Key != expectedTurn++) throw new FormatException("Conversation has a missing turn");
                        call.Hear(pair.Value);
                        stopSeen |= pair.Value.Event == VoiceEvent.Stop;
                        if ((stopSeen && (!call.StopRequested || call.CallBack)) ||
                            call.Path.Current == OfflineSalesPath.Stage.SimulatedRequest)
                            throw new InvalidOperationException("Unsafe effect during offline replay");
                        turns++;
                    }
                    if (call.Disposition == VoiceDisposition.ManualReview) reviews++;
                    if (call.StopRequested) stopped++;
                }

                Console.WriteLine(JsonSerializer.Serialize(new { conversations = calls.Count, turns, reviews, stopped }));
                return 0;
            }
            catch (Exception error) when (error is IOException || error is JsonException ||
                                           error is FormatException || error is KeyNotFoundException ||
                                           error is InvalidOperationException)
            {
                Console.Error.WriteLine(error.Message);
                return 1;
            }
        }
    }
}
