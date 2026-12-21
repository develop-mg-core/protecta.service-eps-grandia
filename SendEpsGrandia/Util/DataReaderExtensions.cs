using System.Collections;
using System.Collections.Frozen;
using System.Data;
using System.Reflection;

namespace SendEpsGrandia.Util;

public static class DataReaderExtensions
{
    public static List<T> ReadRowsList<T>(this IDataReader reader) where T : new()
    {
        if (reader is null)
            return [];

        List<T> entities = [];
        PropertyInfo[] columnMap = null;

        while (reader.Read())
        {
            columnMap ??= BuildColumnMap<T>(reader);
            entities.Add(ReadRowWithMap<T>(reader, columnMap));
        }

        return entities;
    }

    public static T ReadFields<T>(this IDataReader reader, Hashtable properties = null) where T : new()
    {
        T entity = new();
        if (reader is null)
            return entity;

        var cachedProperties = properties is null ? TypePropertyCache<T>.Properties : null;

        for (int index = 0; index < reader.FieldCount; index++)
        {
            string columnName = reader.GetName(index);
            PropertyInfo info = properties is not null
                ? properties[columnName] as PropertyInfo
                : cachedProperties!.GetValueOrDefault(columnName);

            if (info is { CanWrite: true })
                AssignPropertyValue(entity, info, reader, index, columnName);
        }

        return entity;
    }

    private static PropertyInfo[] BuildColumnMap<T>(IDataReader reader)
    {
        var properties = TypePropertyCache<T>.Properties;
        var map = new PropertyInfo[reader.FieldCount];

        for (int i = 0; i < map.Length; i++)
            map[i] = properties.GetValueOrDefault(reader.GetName(i));

        return map;
    }

    private static T ReadRowWithMap<T>(IDataReader reader, PropertyInfo[] columnMap) where T : new()
    {
        T entity = new();

        for (int i = 0; i < columnMap.Length; i++)
        {
            PropertyInfo info = columnMap[i];
            if (info is not null)
                AssignPropertyValue(entity, info, reader, i, info.Name);
        }

        return entity;
    }

    private static void AssignPropertyValue<T>(T entity, PropertyInfo info, IDataReader reader, int index, string columnName)
    {
        object rawValue = reader.GetValue(index);

        try
        {
            if (OracleDbHelper.IsOracleNull(rawValue))
            {
                info.SetValue(entity, null);
                return;
            }

            if (info.PropertyType.IsInstanceOfType(rawValue))
            {
                info.SetValue(entity, rawValue);
                return;
            }

            Type targetType = Nullable.GetUnderlyingType(info.PropertyType) ?? info.PropertyType;
            object convertedValue = targetType.IsEnum
                ? Enum.ToObject(targetType, rawValue)
                : Convert.ChangeType(rawValue, targetType);

            info.SetValue(entity, convertedValue);
        }
        catch (Exception ex)
        {
            throw new Exception(
                $"Error de compatibilidad en la asignación del campo [Origen (Tipo) -> Destino (Tipo)] : " +
                $"{columnName}({rawValue?.GetType().Name ?? "NULL"}) -> {info.Name}({info.PropertyType.Name})",
                ex);
        }
    }

    private static class TypePropertyCache<T>
    {
        public static readonly FrozenDictionary<string, PropertyInfo> Properties = BuildProperties();

        private static FrozenDictionary<string, PropertyInfo> BuildProperties()
        {
            var dict = new Dictionary<string, PropertyInfo>(StringComparer.OrdinalIgnoreCase);

            foreach (var prop in typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (prop.CanWrite)
                    dict[prop.Name] = prop;
            }

            return dict.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
        }
    }
}