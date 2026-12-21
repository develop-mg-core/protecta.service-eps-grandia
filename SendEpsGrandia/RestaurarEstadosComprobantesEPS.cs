using SendEpsGrandia.Entities;
using SendEpsGrandia.Helpers;
using SendEpsGrandia.Repositories;

namespace SendEpsGrandia;

public class RestaurarEstadosComprobantesEPS
{
    private readonly EPSPrintDA _epsDA = new();

    /// <summary>
    /// Método principal del proceso.
    /// Invoca directamente a la capa de datos (EPSPrintDA) de forma síncrona
    /// para devolver a estado 1 aquellos comprobantes con confirmación exitosa previa.
    /// </summary>
    public ErrorServiceVM ExecuteProcess()
    {
        try
        {
            return _epsDA.RestaurarEstadoComprobantesEps();
        }
        catch (Exception ex)
        {
            LogControl.save("RestaurarEstadosComprobantesEPS_Job", $"Error al invocar la capa de datos: {ex}", "3");

            return new ErrorServiceVM
            {
                P_NCODE = "1",
                P_SMESSAGE = $"Error interno en el proceso de restauración: {ex.Message}"
            };
        }
    }
}