using System.Buffers.Binary;
using Needle;

namespace SalesVoice;

static class WavInput
{
    internal static float[] Read(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length is < 44 or > 16 * 1024 * 1024) throw new InvalidDataException("Invalid WAV size.");
        var bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        ReadOnlySpan<byte> data = bytes;
        if (!data[..4].SequenceEqual("RIFF"u8) || !data.Slice(8, 4).SequenceEqual("WAVE"u8)) throw new InvalidDataException();
        long size = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(4)) + 8L;
        if (size != data.Length) throw new InvalidDataException("Incomplete WAV.");
        int rate = 0, align = 0, samplesSize = -1;
        for (int i = 12; i < data.Length;)
        {
            if (data.Length - i < 8) throw new InvalidDataException();
            ReadOnlySpan<byte> id = data.Slice(i, 4);
            uint n = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(i + 4));
            if (n > data.Length - i - 8) throw new InvalidDataException();
            var chunk = data.Slice(i + 8, (int)n);
            if (id.SequenceEqual("fmt "u8))
            {
                if (rate != 0 || n < 16) throw new InvalidDataException();
                var channels = BinaryPrimitives.ReadUInt16LittleEndian(chunk.Slice(2));
                rate = BinaryPrimitives.ReadInt32LittleEndian(chunk.Slice(4));
                align = BinaryPrimitives.ReadUInt16LittleEndian(chunk.Slice(12));
                if (channels is < 1 or > 2 || rate is < 8000 or > 96000 || align < channels || align % channels != 0 || align > 8 * channels)
                    throw new InvalidDataException("Unsupported WAV format.");
            }
            else if (id.SequenceEqual("data"u8))
            {
                if (samplesSize != -1) throw new InvalidDataException();
                samplesSize = (int)n;
            }
            i += 8 + (int)n + (int)(n & 1);
        }
        if (samplesSize <= 0 || rate == 0 || samplesSize % align != 0) throw new InvalidDataException();
        if (samplesSize / align > Whistle.MaxSeconds * rate) throw new InvalidDataException("Utterance exceeds the model window.");
        return Wav.Decode(bytes);
    }
}
