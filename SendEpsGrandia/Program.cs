using System.ServiceProcess;

namespace SendEpsGrandia;

internal static class Program
{
    private static void Main(string[] args)
    {
        ServiceBase.Run([new EPSGenerate()]);
    }
}