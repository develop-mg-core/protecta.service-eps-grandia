using SendEpsGrandia.Entities;
using SendEpsGrandia.Helpers;
using SendEpsGrandia.Repositories;

namespace SendEpsGrandia;

public class LiberarPolizasEPS
{
    private readonly EPSPrintDA _epsDA = new();

    /// <summary>
    /// Método principal del proceso.
    /// Invoca directamente a la capa de datos (EPSPrintDA) de forma síncrona,
    /// liberando pólizas y comprobantes atascados en sub-estados temporales tras 30 minutos.
    /// </summary>
    public ErrorServiceVM ExecuteProcess()
    {
        try
        {
            return _epsDA.LiberarPolizasEpsAtascadas();
        }
        catch (Exception ex)
        {
            LogControl.save("LiberarPolizasEPS_Job", $"Error al invocar la capa de datos: {ex}", "3");

            return new ErrorServiceVM
            {
                P_NCODE = "1",
                P_SMESSAGE = $"Error interno en el proceso de liberación de pólizas: {ex.Message}"
            };
        }
    }
}