using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SendEpsGrandia.Entities;
using SendEpsGrandia.Helpers;
using SendEpsGrandia.Repositories;
using SendEpsGrandia.Util;

namespace SendEpsGrandia;

/// <summary>
/// Procesa el envío de comprobantes (facturas y notas de crédito) a la EPS en segundo plano.
/// Implementa limitación estricta de concurrencia mediante SlotPool y
/// un patrón Circuit Breaker con ventana de enfriamiento (Cooldown) ante caídas masivas de red.
/// </summary>
public class SendComprobantesEpsProcess : GenericMethods
{
    private static readonly SlotPool _slotPool = new();
    private static readonly SimpleCircuitBreaker _circuitBreaker = new(failureThreshold: 3, cooldownSeconds: 60);
    private readonly EPSPrintDA _epsDA = new();

    private const string LOG_TOKEN_ERR = "ErrorComprobantesEPS - 901_Token";
    private const string LOG_TIMEOUT_ERR = "ErrorComprobantesEPS - 902_TimeoutRed";
    private const string LOG_FORMATO_ERR = "ErrorComprobantesEPS - 903_FormatoHtml";
    private const string LOG_GLOBAL_ERR = "ErrorComprobantesEPS - 999_FatalGlobal";
    private const string PROC_ENVIO = "01 - Se envia el JSON a la EPS - Comprobante";
    private const string PROC_RESPUESTA = "02 - Se recibe respuesta de la EPS - Comprobante";

    public void ExecuteProcess()
    {
        try
        {
            // 1. Evaluar Circuit Breaker (enfriamiento de 60s tras 3 fallos consecutivos)
            if (!_circuitBreaker.TryAllowRequest(out bool wasReset))
                return;

            if (wasReset)
                LogControl.save(LOG_TIMEOUT_ERR, "Circuit Breaker: Se ha restablecido el contador tras superar la ventana de enfriamiento (60s). Reanudando envíos.", "1");

            // 2. Inicializar pool de concurrencia y validar slots disponibles
            _slotPool.EnsureInitialized(() => FormatHelper.ParsePositiveInt(_epsDA.GetParamConfig("HILOS_COMPROBANTE_EPS"), 5));

            int slotsDisponibles = _slotPool.AvailableSlots;
            if (slotsDisponibles <= 0)
                return;

            // 3. Solicitar exactamente los registros que caben en los slots libres
            var comprobantesList = _epsDA.GetJobsSendComprobantesEPS(slotsDisponibles);
            if (comprobantesList is not { Count: > 0 })
                return;

            string epsUser = _epsDA.GetParamConfig("EPSUser");
            string epsPwd = _epsDA.GetParamConfig("EPSoPwd");
            string urlTokenEpsSctr = _epsDA.GetParamConfig("urlTokenEPS_Fact_SCTR");
            string urlComprobantesEps = _epsDA.GetParamConfig("urlComprobanteEPS_SCTR");
            int timeoutEps = FormatHelper.ParsePositiveInt(ELog.obtainConfig("timeout_EPS"), 180);

            // 4. Despacho paralelo controlado por SlotPool
            foreach (var item in comprobantesList)
            {
                if (_circuitBreaker.IsOpen)
                {
                    const string msgAbort = "Se abortó el despacho del lote tras registrarse 3 fallos consecutivos hacia la EPS.";
                    LogControl.save(LOG_TIMEOUT_ERR, $"Circuit Breaker Activado: {msgAbort}", "3");
                    _epsDA.InsLogAuthEps(item.P_NID_COTIZACION, PROC_RESPUESTA, urlComprobantesEps, msgAbort, "1", item.NID_PROC);
                    break;
                }

                if (!_slotPool.TryDispatch(() => ProcesarComprobanteAsync(item, urlTokenEpsSctr, urlComprobantesEps, epsUser, epsPwd, timeoutEps)))
                    break;
            }
        }
        catch (Exception exGlobal)
        {
            LogControl.save(LOG_GLOBAL_ERR, $"Fatal Error Global en ExecuteProcess | {exGlobal}", "3");
        }
    }

    private async Task ProcesarComprobanteAsync(
        ComprobantesEpsBM item,
        string urlTokenEpsSctr,
        string urlComprobantesEps,
        string epsUser,
        string epsPwd,
        int timeoutEps)
    {
        try
        {
            string mToken = await ObtenerTokenEpsAsync(urlTokenEpsSctr, epsUser, epsPwd, timeoutEps).ConfigureAwait(false);

            if (string.IsNullOrEmpty(mToken))
            {
                const string errToken = "La EPS devolvió una respuesta vacía o nula al solicitar el token.";
                RegistrarErrorItem(item, 4, urlTokenEpsSctr, errToken, "2", LOG_TOKEN_ERR, $"Token Vacío - NRECEIPT: {item.NRECEIPT} | {errToken}", registrarFalloRed: true);
                return;
            }

            if (!FormatHelper.EsJsonValido(mToken))
            {
                string errHtmlToken = $"Error de Formato: El token devuelto no es JSON. Contenido recibido: {mToken}";
                RegistrarErrorItem(item, 4, urlTokenEpsSctr, errHtmlToken, mToken, LOG_TOKEN_ERR, $"Token HTML/Inválido - NRECEIPT: {item.NRECEIPT} | {errHtmlToken}", registrarFalloRed: true);
                return;
            }

            var sQuoteResult = JsonConvert.DeserializeObject<AuthEPSResult>(mToken);
            if (sQuoteResult is not null && string.Equals(sQuoteResult.success, "true", StringComparison.OrdinalIgnoreCase))
            {
                bool envioExitoso = await EnviarComprobanteEpsAsync(item, urlComprobantesEps, sQuoteResult.token, timeoutEps).ConfigureAwait(false);

                if (envioExitoso)
                    _circuitBreaker.RecordSuccess();
                else
                    _circuitBreaker.RecordFailure();
            }
            else
            {
                string errAuth = $"Autenticación rechazada por la EPS. JSON recibido: {mToken}";
                RegistrarErrorItem(item, 4, urlTokenEpsSctr, errAuth, mToken, LOG_TOKEN_ERR, $"Auth EPS Falló - NRECEIPT: {item.NRECEIPT} | {errAuth}", registrarFalloRed: false);
            }
        }
        catch (TaskCanceledException exTimeout)
        {
            string errTimeout = $"Timeout de red ({timeoutEps}s / 504 Gateway Timeout). Detalle: {exTimeout.Message}";
            RegistrarErrorItem(item, 3, urlComprobantesEps, errTimeout, "5", LOG_TIMEOUT_ERR, $"Timeout EPS ({timeoutEps}s) - NRECEIPT: {item.NRECEIPT} | {exTimeout}", registrarFalloRed: true);
        }
        catch (Exception ex)
        {
            RegistrarErrorItem(item, 3, urlComprobantesEps, ex.ToString(), "6", LOG_GLOBAL_ERR, $"Excepción Item - NRECEIPT: {item.NRECEIPT} | {ex}", registrarFalloRed: true);
        }
    }

    private static async Task<string> ObtenerTokenEpsAsync(string urlToken, string usuario, string clave, int timeoutSeconds)
    {
        string jsonCredentials = JsonConvert.SerializeObject(new { usuario, clave });
        var result = await HttpClientHelper.PostJsonAsync(urlToken, jsonCredentials, timeoutSeconds: timeoutSeconds).ConfigureAwait(false);
        return result.IsSuccess ? result.Content : string.Empty;
    }

    private async Task<bool> EnviarComprobanteEpsAsync(ComprobantesEpsBM item, string urlComprobantesEps, string token, int timeoutSeconds)
    {
        var formatObject = new
        {
            codigoProcesoTransaccion = item.NID_PROC,
            TipoComprobanteEmitir = item.SBILLTYPE,
            SerieComprobanteEmitir = item.NINSUR_AREA,
            NumeroComprobanteEmitir = item.NBILLNUM,
            TipoComprobanteNC = string.IsNullOrEmpty(item.SBILLTYPE_O) ? null : item.SBILLTYPE_O,
            SerieComprobanteNC = string.IsNullOrEmpty(item.NINSUR_AREA_O) ? null : item.NINSUR_AREA_O,
            NumeroComprobanteNC = string.IsNullOrEmpty(item.NBILLNUM_O) ? null : item.NBILLNUM_O
        };

        string jsonComprobante = JsonConvert.SerializeObject(formatObject);
        _epsDA.InsLogAuthEps(item.P_NID_COTIZACION, PROC_ENVIO, urlComprobantesEps, jsonComprobante, "3", item.NID_PROC);

        var httpResult = await HttpClientHelper.PostJsonAsync(urlComprobantesEps, jsonComprobante, token, timeoutSeconds).ConfigureAwait(false);
        string responseBody = httpResult.Content;
        _epsDA.InsLogAuthEps(item.P_NID_COTIZACION, PROC_RESPUESTA, urlComprobantesEps, responseBody, "4", item.NID_PROC);

        if (!httpResult.IsSuccess)
        {
            string errorDetalle = $"Error HTTP Infraestructura: {(int)httpResult.StatusCode} ({httpResult.ReasonPhrase}). Respuesta del servidor: {responseBody}";
            RegistrarErrorItem(item, 5, urlComprobantesEps, errorDetalle, responseBody, LOG_TIMEOUT_ERR, $"Error HTTP {httpResult.StatusCode} - NRECEIPT: {item.NRECEIPT} | {errorDetalle}", registrarFalloRed: false);
            return false;
        }

        if (!FormatHelper.EsJsonValido(responseBody))
        {
            string errorHtml = $"Error Formato: Se esperaba JSON pero se recibió HTML o texto plano. Contenido: {responseBody}";
            RegistrarErrorItem(item, 5, urlComprobantesEps, errorHtml, responseBody, LOG_FORMATO_ERR, $"Formato Inválido (No JSON) - NRECEIPT: {item.NRECEIPT} | {errorHtml}", registrarFalloRed: false);
            return false;
        }

        var responseObject = JObject.Parse(responseBody.Trim());
        bool isSuccess = responseObject["success"]?.Value<bool>() ?? false;
        string messageResponse = responseObject["message"]?.Value<string>() ?? string.Empty;

        // Validación de idempotencia: verificar si el comprobante ya existía previamente en la EPS
        bool esVentaExistente = !isSuccess && messageResponse.Contains("Ya existe una venta", StringComparison.OrdinalIgnoreCase);

        _epsDA.UpdStatusComprobantesEPS(item, item.NTIMES, isSuccess || esVentaExistente ? 1 : 5);
        return true;
    }

    private void RegistrarErrorItem(
        ComprobantesEpsBM item,
        int estado,
        string url,
        string detalleBd,
        string resultadoBd,
        string logTag,
        string logMensaje,
        bool registrarFalloRed)
    {
        if (registrarFalloRed)
            _circuitBreaker.RecordFailure();

        _epsDA.UpdStatusComprobantesEPS(item, item.NTIMES, estado);
        _epsDA.InsLogAuthEps(item.P_NID_COTIZACION, PROC_RESPUESTA, url, detalleBd, resultadoBd, item.NID_PROC);
        LogControl.save(logTag, logMensaje, "3");
    }
}