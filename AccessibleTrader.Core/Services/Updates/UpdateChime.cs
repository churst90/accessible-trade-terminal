namespace AccessibleTrader.Core.Services.Updates;

/// <summary>
/// The update chime's notes, shared by the earcon (terminal open) and the sound file the server
/// plays when the browser is closed, so both are the same sound (Cody, 2026-12-24: "a chime that
/// plays when there's an update whether the app is open or closed").
/// </summary>
public static class UpdateChime
{
    public readonly record struct Note(double Frequency, double Seconds, double StartMs, float Volume);

    /// <summary>
    /// An open fifth then the octave, on the soft triangle: a doorbell rather than the take-profit
    /// fanfare (a sine major arpeggio) or Success's two-note octave.
    /// </summary>
    public static readonly IReadOnlyList<Note> Notes = new Note[]
    {
        new(784, 0.14, 0, 0.12f),     // G5
        new(1175, 0.14, 160, 0.12f),  // D6
        new(1568, 0.45, 320, 0.11f),  // G6, held
    };

    public const string Wave = "triangle";

    /// <summary>The file the server plays, in the app data folder's sounds folder.</summary>
    public const string FileName = "update.wav";

    /// <summary>The chime as a 16-bit mono WAV, each note fading out over its length.</summary>
    public static byte[] Wav(int rate = 22050)
    {
        double end = Notes.Max(n => n.StartMs / 1000 + n.Seconds);
        int samples = (int)Math.Ceiling(end * rate);
        var mix = new double[samples];
        foreach (var n in Notes)
        {
            int start = (int)(n.StartMs / 1000 * rate);
            int length = (int)(n.Seconds * rate);
            for (int i = 0; i < length && start + i < samples; i++)
            {
                double t = (double)i / rate;
                double phase = t * n.Frequency % 1.0;
                double triangle = 4 * Math.Abs(phase - 0.5) - 1;
                double fade = 1.0 - (double)i / length;
                // The earcon volumes are for the synth's mix; the file plays alone, so louder.
                mix[start + i] += triangle * fade * n.Volume * 3;
            }
        }

        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        int dataLen = samples * 2;
        w.Write("RIFF"u8); w.Write(36 + dataLen); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(dataLen);
        foreach (double s in mix) w.Write((short)(Math.Clamp(s, -1, 1) * short.MaxValue));
        w.Flush();
        return ms.ToArray();
    }
}
