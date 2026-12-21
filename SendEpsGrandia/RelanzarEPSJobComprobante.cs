using SendEpsGrandia.Entities;
using SendEpsGrandia.Helpers;
using SendEpsGrandia.Repositories;

namespace SendEpsGrandia;

public class RelanzarEPSJobComprobante
{
    private const int MaxConcurrency = 5;
    private readonly EPSPrintDA _epsDA = new();

    public ErrorServiceVM ExecuteProcess() =>
        ExecuteProcessAsync().GetAwaiter().GetResult();

    public async Task<ErrorServiceVM> ExecuteProcessAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var jobsList = _epsDA.GetManagementEPS(11);

            if (jobsList is not { Count: > 0 })
            {
                return new ErrorServiceVM
                {
                    P_NCODE = "0",
                    P_SMESSAGE = "No existen registros pendientes por procesar."
                };
            }

            var parallelOptions = new ParallelOptions
            {
                MaxDegreeOfParallelism = MaxConcurrency,
                CancellationToken = cancellationToken
            };

            await Parallel.ForEachAsync(jobsList, parallelOptions, async (job, _) =>
            {
                try
                {
                    job.NRESEND = 2;
                    var result = await PolicyGenerate(job).ConfigureAwait(false);

                    if (result is { P_NCODE: not "0" })
                        LogControl.save("ExecuteProcess_Item", $"Error en NIDHEADERPROC {job.NIDHEADERPROC}: {result.P_SMESSAGE}", "3");
                }
                catch (Exception exTask)
                {
                    LogControl.save("ExecuteProcess_Task", $"Error en NIDHEADERPROC {job.NIDHEADERPROC}: {exTask}", "3");
                }
            }).ConfigureAwait(false);

            return new ErrorServiceVM
            {
                P_NCODE = "0",
                P_SMESSAGE = $"Proceso de relanzamiento finalizado correctamente para {jobsList.Count} registros."
            };
        }
        catch (Exception ex)
        {
            LogControl.save("RelanzarEPSJobComprobante_Job", $"Error al invocar la capa de datos: {ex}", "3");

            return new ErrorServiceVM
            {
                P_NCODE = "1",
                P_SMESSAGE = $"Error interno en el proceso de relanzamiento: {ex.Message}"
            };
        }
    }

    public Task<ErrorServiceVM> PolicyGenerate(EPSJobVM job) => SendDataEps(job);

    public Task<ErrorServiceVM> SendDataEps(EPSJobVM job) => _epsDA.SendDataEPS(job, 1);
}