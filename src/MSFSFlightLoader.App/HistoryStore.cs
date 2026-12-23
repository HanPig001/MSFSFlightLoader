using System.IO;
using System.Text.Json;

namespace MSFSFlightLoader.App;

internal static class HistoryStore
{
    public static string HistoryDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MSFSFlightLoader");

    public static string HistoryFilePath => Path.Combine(HistoryDirectory, "history.json");

    public static IReadOnlyList<double> Load()
    {
        try
        {
            if (!File.Exists(HistoryFilePath))
            {
                return [];
            }
            string json = File.ReadAllText(HistoryFilePath);
            return JsonSerializer.Deserialize<List<double>>(json) ?? [];
        }
        catch
        {
            return [];
        }
    }

    public static void Save(IReadOnlyList<double> samples)
    {
        try
        {
            Directory.CreateDirectory(HistoryDirectory);
            string json = JsonSerializer.Serialize(samples);
            File.WriteAllText(HistoryFilePath, json);
        }
        catch
        {
            // ignore non-fatal persistence errors
        }
    }
}
