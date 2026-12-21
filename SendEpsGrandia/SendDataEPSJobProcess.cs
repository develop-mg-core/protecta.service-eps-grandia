using SendEpsGrandia.Entities;
using SendEpsGrandia.Helpers;
using SendEpsGrandia.Repositories;
using SendEpsGrandia.Util;

namespace SendEpsGrandia;

/// <summary>
/// Procesa el envío de trabajos EPS en segundo plano de manera asíncrona.
/// Garantiza la limitación estricta de hilos en paralelo mediante SlotPool.
/// </summary>
public class SendDataEPSJobProcess : GenericMethods
{
    private static readonly SlotPool _slotPool = new();
    private readonly EPSPrintDA _epsPrintDA = new();

    public void ExecuteProcess()
    {
        _slotPool.EnsureInitialized(() => FormatHelper.ParsePositiveInt(_epsPrintDA.GetParamConfig("HILOS_POLIZA_EPS"), 5));

        int slotsDisponibles = _slotPool.AvailableSlots;
        if (slotsDisponibles <= 0)
            return;

        var jobsList = _epsPrintDA.GetJobList(slotsDisponibles);
        if (jobsList is not { Count: > 0 })
            return;

        foreach (var job in jobsList)
        {
            if (!_slotPool.TryDispatch(
                    () => PolicyGenerate(job),
                    ex => LogControl.save("ExecuteProcess_Task", ex.ToString(), "3")))
            {
                break;
            }
        }
    }

    public Task<ErrorServiceVM> PolicyGenerate(EPSJobVM job) => SendDataEps(job);

    public Task<ErrorServiceVM> SendDataEps(EPSJobVM job) => _epsPrintDA.SendDataEPS(job);
}