using System.Text.Json;

namespace BuildingStore;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        try
        {
            var file = Path.Combine(AppContext.BaseDirectory, "settings.json");
            using var json = JsonDocument.Parse(File.ReadAllText(file));
            var connectionString = json.RootElement.GetProperty("connectionString").GetString();
            if (string.IsNullOrWhiteSpace(connectionString)) throw new JsonException();
            var name = json.RootElement.TryGetProperty("storeName", out var value) ? value.GetString() : null;
            Application.Run(new StoreForm(new StoreData(connectionString), name ?? "Строительный магазин"));
        }
        catch (Exception exception) when (exception is IOException or JsonException or KeyNotFoundException)
        {
            MessageBox.Show("Проверьте settings.json рядом с программой.", "Настройки подключения",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
