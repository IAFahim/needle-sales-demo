using System;
using System.Threading;

namespace Needle;

public sealed unsafe partial class NeedleSession
{
    public static int ConfidenceRowCount(Model model)
    {
        var head = model.Confidence;
        if (head == null) return 0;
        var rows = checked(head->Rows * head->Probes);
        _ = checked(rows * (model.Info.HiddenSize + 1));
        return rows;
    }

    public void CopyConfidenceRows(Span<float> destination)
    {
        if (Volatile.Read(ref disposed) != 0) throw new ObjectDisposedException(nameof(NeedleSession));
        if (confidenceScratch == null) throw new InvalidOperationException("The session has no confidence head.");
        var length = checked(ConfidenceRowCount(model) * model.Info.HiddenSize);
        if (destination.Length != length)
            throw new ArgumentException($"Expected space for {length} confidence row values.", nameof(destination));
        new ReadOnlySpan<float>(confidenceScratch, length).CopyTo(destination);
    }
}
