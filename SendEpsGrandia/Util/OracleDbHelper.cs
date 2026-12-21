using Oracle.ManagedDataAccess.Client;
using Oracle.ManagedDataAccess.Types;
using System.Collections.Concurrent;
using System.Configuration;
using System.Data;

namespace SendEpsGrandia.Util;

public static class OracleDbHelper
{
    private static readonly ConcurrentDictionary<string, string> _connectionStringsCache =
        new(StringComparer.OrdinalIgnoreCase);

    public static string GetConnectionString(string name = "Conexion") =>
        _connectionStringsCache.GetOrAdd(name, key =>
            ConfigurationManager.ConnectionStrings[key]?.ConnectionString
            ?? throw new ConfigurationErrorsException($"No se encontró la cadena de conexión '{key}' en App.config."));

    public static OracleConnection CreateConnection(string connectionName = "Conexion") =>
        new(GetConnectionString(connectionName));

    public static OracleCommand CreateStoredProc(OracleConnection connection, string spName) =>
        new(spName, connection) { CommandType = CommandType.StoredProcedure };

    public static bool IsOracleNull(object value) =>
        value is null or DBNull || value is INullable { IsNull: true };

    public static string GetOutputString(OracleParameter param, string defaultValue = "") =>
        IsOracleNull(param.Value) ? defaultValue : param.Value.ToString() ?? defaultValue;

    public static int GetOutputInt(OracleParameter param, int defaultValue = 0) =>
        IsOracleNull(param.Value) ? defaultValue : (int.TryParse(param.Value.ToString(), out int val) ? val : defaultValue);

    public static string ReadString(IDataRecord record, string column, string defaultValue = "")
    {
        object val = record[column];
        return val is null or DBNull ? defaultValue : val.ToString() ?? defaultValue;
    }

    public static int ReadInt32(IDataRecord record, string column)
    {
        object val = record[column];
        return val is null or DBNull ? 0 : Convert.ToInt32(val);
    }

    public static long ReadInt64(IDataRecord record, string column)
    {
        object val = record[column];
        return val is null or DBNull ? 0L : Convert.ToInt64(val);
    }

    public static decimal ReadDecimal(IDataRecord record, string column)
    {
        object val = record[column];
        return val is null or DBNull ? 0m : Convert.ToDecimal(val);
    }

    public static string ReadDateString(IDataRecord record, string column, string format)
    {
        object val = record[column];
        if (val is null or DBNull) return string.Empty;
        if (val is DateTime dt) return dt.ToString(format);

        string text = val.ToString() ?? string.Empty;
        return DateTime.TryParse(text, out DateTime parsed) ? parsed.ToString(format) : text;
    }
}