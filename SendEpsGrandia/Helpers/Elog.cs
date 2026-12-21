using System.Collections.Frozen;
using System.Configuration;

namespace SendEpsGrandia.Helpers;

public class ELog
{
    private static readonly FrozenDictionary<string, string> _appSettingsCache = LoadAppSettings();

    private static FrozenDictionary<string, string> LoadAppSettings()
    {
        try
        {
            var settings = ConfigurationManager.AppSettings;
            return settings.AllKeys
                .Where(k => !string.IsNullOrWhiteSpace(k))
                .ToFrozenDictionary(
                    k => k!,
                    k => settings[k] ?? string.Empty,
                    StringComparer.OrdinalIgnoreCase);
        }
        catch
        {
            return FrozenDictionary<string, string>.Empty;
        }
    }

    public static string obtainConfig(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        return _appSettingsCache.TryGetValue(value, out var configValue)
            ? configValue
            : null;
    }
}

public class LogControl
{
    private static readonly Lock _fileLock = new();
    private static readonly string _separator = new('=', 85);

    /// <summary>
    /// Guarda el log usando las rutas configuradas en App.config (pathLog1, pathLog2, pathLog3 o pathLog como respaldo).
    /// Tipos: 1: seguimiento / 2: json / 3: error.
    /// </summary>
    public static void save(string method, string message, string typeLog, string provider = "PD")
    {
        try
        {
            typeLog = typeLog == "1" ? "2" : typeLog;

            string basePath = ResolveLogPath(typeLog);
            if (string.IsNullOrWhiteSpace(basePath))
                return;

            DateTime now = DateTime.Now;
            string safeMethod = string.IsNullOrWhiteSpace(method) ? "General" : method;
            string folderPath = Path.Combine(basePath, now.ToString("yyyyMMdd"));
            string filePath = Path.Combine(folderPath, $"{safeMethod}.txt");

            // Se construye el texto fuera del lock para reducir el tiempo de bloqueo entre hilos
            string entry =
                $"{safeMethod} - {now:HH:mm:ss:ffff}{Environment.NewLine}" +
                $"{message}{Environment.NewLine}" +
                $"{_separator}{Environment.NewLine}{Environment.NewLine}";

            lock (_fileLock)
            {
                Directory.CreateDirectory(folderPath);
                File.AppendAllText(filePath, entry);
            }
        }
        catch
        {
            // Silencioso para no interrumpir la ejecución del servicio
        }
    }

    private static string ResolveLogPath(string typeLog)
    {
        string path = !string.IsNullOrWhiteSpace(typeLog)
            ? ELog.obtainConfig($"pathLog{typeLog}")
            : null;

        return string.IsNullOrWhiteSpace(path)
            ? ELog.obtainConfig("pathLog")
            : path;
    }
}