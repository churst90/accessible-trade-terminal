using System.Globalization;
using System.Text;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Indicators;
using Microsoft.Extensions.DependencyInjection;

namespace AccessibleTrader.StrategyLab;

/// <summary>
/// Writes every bar of one snapshot with every Cipher A and Cipher B component the shipped engine
/// computes, one column per component (prefixed A. and B.), so a study can be done outside C#.
/// Exploration only: it tests nothing and prints no verdict. Markers are NaN where they do not
/// fire; a reader that wants onsets must look for NaN → value itself.
/// <para>
/// <c>--resample 1w</c> builds the bars with the app's own <see cref="ResamplerService"/> first, so a
/// weekly Cipher can be read from a venue that serves no weekly candles. The last bucket may be a
/// week still in progress; a reader must use only weeks that had closed at its decision time.
/// </para>
/// </summary>
public static class CipherDumpCommand
{
    public static async Task<int> RunAsync(string snapshotPath, string outPath, string? resample = null)
    {
        var snap = SnapshotCommand.Load(snapshotPath);
        var bars = resample is null ? snap.Bars : new ResamplerService().Resample(snap.Bars, resample);
        var engine = LabHost.Build().Services.GetRequiredService<IIndicatorEngine>();
        var p = new Dictionary<string, object> { ["__symbol"] = snap.Symbol };
        var a = await engine.CalculateAsync("CIPHER_A", bars, p, default);
        var b = await engine.CalculateAsync("CIPHER_B", bars, new Dictionary<string, object>(p), default);
        var cols = a.Select(kv => (Name: "A." + kv.Key, Value: kv.Value)).Concat(b.Select(kv => (Name: "B." + kv.Key, Value: kv.Value)))
                    .Where(c => c.Value.Length == bars.Count).ToList();

        var sb = new StringBuilder();
        sb.Append("time,open,high,low,close,volume");
        foreach (var c in cols) sb.Append(',').Append(c.Name.Replace(',', ';'));
        sb.AppendLine();
        var ci = CultureInfo.InvariantCulture;
        for (int i = 0; i < bars.Count; i++)
        {
            var x = bars[i];
            sb.Append(x.Date.ToString("yyyy-MM-ddTHH:mm", ci)).Append(',')
              .Append(x.Open.ToString(ci)).Append(',').Append(x.High.ToString(ci)).Append(',')
              .Append(x.Low.ToString(ci)).Append(',').Append(x.Close.ToString(ci)).Append(',')
              .Append(x.Volume.ToString(ci));
            foreach (var c in cols) sb.Append(',').Append(double.IsNaN(c.Value[i]) ? "" : c.Value[i].ToString("R", ci));
            sb.AppendLine();
        }
        await File.WriteAllTextAsync(outPath, sb.ToString());
        Console.WriteLine($"{bars.Count} bars, {cols.Count} components → {outPath}");
        return 0;
    }
}
