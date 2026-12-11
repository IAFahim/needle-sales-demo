using System;
using System.IO;
using System.Reflection;
using System.Text.Json;
using Needle;

namespace SalesVoice.Experiment
{
    public sealed unsafe class HeadDump : IDisposable
    {
        static readonly FieldInfo PooledRowsField = typeof(NeedleSession).GetField("confidenceScratch", BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new InvalidOperationException("This Needle build has no NeedleSession.confidenceScratch, so the head inputs cannot be dumped.");
        readonly int pooledRowBytes;
        readonly FileStream pooledRows;
        readonly StreamWriter index;
        int records;

        public HeadDump(string pathPrefix, int headRows, int hiddenSize)
        {
            if (headRows <= 0) throw new ArgumentOutOfRangeException(nameof(headRows), "--head-rows must be the head's probe row count, (layers + 1) * probes.");
            pooledRowBytes = checked(headRows * hiddenSize * sizeof(float));
            pooledRows = new FileStream(pathPrefix + ".f32", FileMode.CreateNew, FileAccess.Write);
            index = new StreamWriter(new FileStream(pathPrefix + ".jsonl", FileMode.CreateNew, FileAccess.Write));
        }

        public void Write(NeedleSession session, string lineId, string pass, string? name, string? args, string? label, CallResult result)
        {
            var scratchStart = Pointer.Unbox(PooledRowsField.GetValue(session) ?? throw new InvalidOperationException("The session has no confidence head."));
            pooledRows.Write(new ReadOnlySpan<byte>(scratchStart, pooledRowBytes));
            index.WriteLine(JsonSerializer.Serialize(new { record = records++, id = lineId, pass, name, args, label, conf = result.Confidence, head = result.HeadConfidence, decode = result.DecodeConfidence }));
        }

        public void Dispose()
        {
            pooledRows.Dispose();
            index.Dispose();
        }
    }
}
