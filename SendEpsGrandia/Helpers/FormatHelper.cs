using System.Globalization;

namespace SendEpsGrandia.Helpers;

public static class FormatHelper
{
    private static readonly string[] _formatosFechaMultiples =
    [
        "dd/MM/yyyy",
        "dd/MM/yyyy HH:mm:ss",
        "dd/MM/yyyy hh:mm:ss tt",
        "yyyy-MM-dd",
        "yyyy-MM-dd HH:mm:ss"
    ];

    public static string Truncate(string value, int maxLength) =>
        string.IsNullOrEmpty(value)
            ? string.Empty
            : (value.Length > maxLength ? value[..maxLength] : value);

    public static int ParsePositiveInt(string value, int defaultValue) =>
        int.TryParse(value, out int parsed) && parsed > 0 ? parsed : defaultValue;

    public static bool EsJsonValido(string texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
            return false;

        ReadOnlySpan<char> span = texto.AsSpan().Trim();
        return span.Length >= 2 &&
               ((span[0] == '{' && span[^1] == '}') ||
                (span[0] == '[' && span[^1] == ']'));
    }

    public static string FormatearFechaIso(string fecha)
    {
        if (string.IsNullOrWhiteSpace(fecha))
            return string.Empty;

        return DateTime.TryParseExact(fecha, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime parsed)
            ? parsed.ToString("yyyy-MM-dd")
            : fecha;
    }

    public static string ParseFechaMultiFormatoIso(string valor)
    {
        if (string.IsNullOrWhiteSpace(valor))
            return null;

        string trimmed = valor.Trim();
        if (DateTime.TryParseExact(trimmed, _formatosFechaMultiples, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime fecha) ||
            DateTime.TryParse(trimmed, CultureInfo.InvariantCulture, DateTimeStyles.None, out fecha))
        {
            return fecha.ToString("yyyy-MM-dd");
        }

        return trimmed.Split(' ')[0];
    }

    public static decimal ParseDecimalInvariante(string valor)
    {
        if (string.IsNullOrWhiteSpace(valor))
            return 0m;

        return decimal.TryParse(valor.Trim().Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out decimal res)
            ? res
            : 0m;
    }
}