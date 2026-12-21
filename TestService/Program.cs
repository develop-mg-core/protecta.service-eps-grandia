using SendEpsGrandia;

namespace TestService;

internal class Program
{
    private static async Task Main(string[] args)
    {
        Console.WriteLine("==================================================");
        Console.WriteLine("       INICIO DE PRUEBAS - SEND EPS GRANDIA       ");
        Console.WriteLine("==================================================");

        try
        {
            var wsProcess = new EPSGenerate();

            // -----------------------------------------------------------------
            // Descomenta ÚNICAMENTE el servicio que quieras probar manualmente:
            // -----------------------------------------------------------------

            // Opción A: Probar invocando el manejador del Timer de EPSGenerate
            // wsProcess.OnTimerExecuteSendDataEPSJobProcess(null, null);
            // wsProcess.OnTimerExecuteSendComprobantesEPSJobPrintProcess(null, null);
            // wsProcess.OnTimerExecuteRestaurarEstadosComprobanteEPSProcess(null, null);
            // wsProcess.OnTimerExecuteLiberarPolizasEPSProcess(null, null);
            // wsProcess.OnTimerExecuteRelanzarEPSComprobantesProcess(null, null);

            // Opción B: Probar el relanzamiento de comprobantes directamente
            Console.WriteLine("Ejecutando RelanzarEPSJobComprobante...");
            var relanzarJob = new RelanzarEPSJobComprobante();
            var resultado = await relanzarJob.ExecuteProcessAsync();

            Console.WriteLine($"[RESULTADO] Código: {resultado?.P_NCODE} | Mensaje: {resultado?.P_SMESSAGE}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[ERROR EXCEPCION] {ex}");
        }

        Console.WriteLine("==================================================");
        Console.WriteLine("  PROCESO FINALIZADO - Presione ENTER para salir  ");
        Console.WriteLine("==================================================");
        Console.ReadLine();
    }
}