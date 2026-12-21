using SendEpsGrandia.Helpers;

namespace SendEpsGrandia.Util;

public class GenericMethods
{
    public static string GetValueConfig(string key) => ELog.obtainConfig(key);
}