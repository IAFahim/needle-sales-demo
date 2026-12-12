using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using Needle;

namespace SalesVoice.Experiment
{
    internal sealed class HeadDump : IDisposable
    {
        readonly float[] rowBuffer;
        readonly FileStream pooledRows;
        readonly StreamWriter index;
        int records;

        internal static int BufferLength(Model model, int headRows)
        {
            var expected = NeedleSession.ConfidenceRowCount(model);
            if (expected == 0) throw new InvalidOperationException("--head-dump requires a model with a confidence head.");
            if (headRows != expected) throw new ArgumentOutOfRangeException(nameof(headRows), $"--head-rows must equal the model's {expected} confidence rows.");
            return checked(expected * model.Info.HiddenSize);
        }

        public HeadDump(string pathPrefix, int bufferLength)
        {
            rowBuffer = new float[bufferLength];
            var rowsPath = pathPrefix + ".f32";
            pooledRows = new FileStream(rowsPath, FileMode.CreateNew, FileAccess.Write);
            try
            {
                index = new StreamWriter(new FileStream(pathPrefix + ".jsonl", FileMode.CreateNew, FileAccess.Write));
            }
            catch
            {
                pooledRows.Dispose();
                File.Delete(rowsPath);
                throw;
            }
        }

        public void Write(NeedleSession session, string lineId, string pass, string? name, string? args, string? label, CallResult result)
        {
            session.CopyConfidenceRows(rowBuffer);
            pooledRows.Write(MemoryMarshal.AsBytes(rowBuffer.AsSpan()));
            index.WriteLine(JsonSerializer.Serialize(new { record = records++, id = lineId, pass, name, args, label, conf = result.Confidence, head = result.HeadConfidence, decode = result.DecodeConfidence }));
        }

        public void Dispose()
        {
            pooledRows.Dispose();
            index.Dispose();
        }
    }
}
