using Newtonsoft.Json;
using Oracle.ManagedDataAccess.Client;
using Oracle.ManagedDataAccess.Types;
using SendEpsGrandia.Entities;
using SendEpsGrandia.Helpers;
using SendEpsGrandia.Util;
using System.Collections.Concurrent;
using System.Data;

namespace SendEpsGrandia.Repositories;

public class EPSPrintDA : GenericMethods
{
    private const string LOG_TIMEOUT_ERR = "ErrorSendDataEPS - 902_TimeoutRed";
    private const long ParamCacheTtlMs = 5 * 60 * 1000;

    private static readonly ConcurrentDictionary<string, (string Value, long ExpiresAt)> _paramConfigCache =
        new(StringComparer.OrdinalIgnoreCase);

    public string GetParamConfig(string param)
    {
        if (string.IsNullOrWhiteSpace(param))
            return string.Empty;

        long now = Environment.TickCount64;
        if (_paramConfigCache.TryGetValue(param, out var cached) && now < cached.ExpiresAt)
            return cached.Value;

        try
        {
            using var cn = OracleDbHelper.CreateConnection();
            using var cmd = OracleDbHelper.CreateStoredProc(cn, GenericProcedures.sp_Rea_Param_config);

            cmd.Parameters.Add("P_STYPE", OracleDbType.Varchar2, param, ParameterDirection.Input);
            var pSData = new OracleParameter("P_SDATA", OracleDbType.Varchar2, 100, null, ParameterDirection.Output);
            cmd.Parameters.Add(pSData);

            cn.Open();
            cmd.ExecuteNonQuery();

            string result = OracleDbHelper.GetOutputString(pSData);
            if (!string.IsNullOrEmpty(result))
                _paramConfigCache[param] = (result, now + ParamCacheTtlMs);

            return result;
        }
        catch (Exception ex)
        {
            LogControl.save("GetParamConfig", $"Error BD Parámetro: {param} | {ex}", "3");
            return string.Empty;
        }
    }

    public List<EPSJobVM> GetJobList(int cantidadSolicitada)
    {
        List<EPSJobVM> jobsList = [];

        try
        {
            using var cn = OracleDbHelper.CreateConnection();
            using var cmd = OracleDbHelper.CreateStoredProc(cn, GenericProcedures.sp_SendEPSJob);

            cmd.Parameters.Add("P_CANTIDAD_SOLICITADA", OracleDbType.Int32, cantidadSolicitada, ParameterDirection.Input);
            cmd.Parameters.Add("P_COD_ERR", OracleDbType.Int32, ParameterDirection.Output);
            cmd.Parameters.Add("P_SMESSAGE", OracleDbType.Varchar2, 4000, null, ParameterDirection.Output);
            cmd.Parameters.Add("C_TABLE", OracleDbType.RefCursor, ParameterDirection.Output);

            cn.Open();
            using var reader = cmd.ExecuteReader();

            while (reader.Read())
                jobsList.Add(new EPSJobVM { NIDHEADERPROC = OracleDbHelper.ReadInt64(reader, "NIDHEADERPROC") });
        }
        catch (Exception ex)
        {
            LogControl.save("GetJobList", ex.ToString(), "3");
            jobsList.Clear();
        }

        return jobsList;
    }

    public List<ComprobantesEpsBM> GetJobsSendComprobantesEPS(int cantidadSolicitada)
    {
        List<ComprobantesEpsBM> response = [];

        try
        {
            using var cn = OracleDbHelper.CreateConnection();
            using var cmd = OracleDbHelper.CreateStoredProc(cn, GenericProcedures.sp_GetComprobantesJob);

            cmd.Parameters.Add("P_CANTIDAD_SOLICITADA", OracleDbType.Int32, cantidadSolicitada, ParameterDirection.Input);
            cmd.Parameters.Add("P_COD_ERR", OracleDbType.Int32, ParameterDirection.Output);
            cmd.Parameters.Add("P_SMESSAGE", OracleDbType.Varchar2, 4000, null, ParameterDirection.Output);
            cmd.Parameters.Add("C_TABLE", OracleDbType.RefCursor, ParameterDirection.Output);

            cn.Open();
            using var reader = cmd.ExecuteReader();

            while (reader.Read())
            {
                response.Add(new ComprobantesEpsBM
                {
                    NID_PROC = OracleDbHelper.ReadString(reader, "NID_PROC"),
                    SBILLTYPE = OracleDbHelper.ReadString(reader, "SBILLTYPE"),
                    NINSUR_AREA = OracleDbHelper.ReadString(reader, "NINSUR_AREA"),
                    NBILLNUM = OracleDbHelper.ReadString(reader, "NBILLNUM"),
                    NRECEIPT = OracleDbHelper.ReadInt64(reader, "NRECEIPT"),
                    P_NID_COTIZACION = OracleDbHelper.ReadInt32(reader, "NID_COTIZACION"),
                    NTIMES = OracleDbHelper.ReadInt32(reader, "NTIMES"),
                    SBILLTYPE_O = OracleDbHelper.ReadString(reader, "SBILLTYPE_O"),
                    NINSUR_AREA_O = OracleDbHelper.ReadString(reader, "NINSUR_AREA_O"),
                    NBILLNUM_O = OracleDbHelper.ReadString(reader, "NBILLNUM_O")
                });
            }
        }
        catch (Exception ex)
        {
            LogControl.save("GetJobsSendComprobantesEPS", ex.ToString(), "3");
            response.Clear();
        }

        return response;
    }

    public void InsLogAuthEps(long cotizacion, string proceso, string url, string parametros, string resultados, string nid_proc = null) =>
        InsertLogCore(cotizacion, proceso, url, parametros, resultados, nid_proc, "InsLogAuthEps", $"Error BD InsLogAuthEps - COTIZACION: {cotizacion} | ");

    public void InsertLog(long cotizacion, string proceso, string url, string parametros, string resultados, string nid_proc = null) =>
        InsertLogCore(cotizacion, proceso, url, parametros ?? string.Empty, resultados, nid_proc, "InsertLog", string.Empty);

    private static void InsertLogCore(long cotizacion, string proceso, string url, string parametros, string resultados, string nid_proc, string logTag, string errorPrefix)
    {
        try
        {
            using var cn = OracleDbHelper.CreateConnection();
            using var cmd = OracleDbHelper.CreateStoredProc(cn, GenericProcedures.sp_InsertarLogAuth);

            cmd.Parameters.Add("P_NID_COTIZACION", OracleDbType.Int64).Value = cotizacion;
            cmd.Parameters.Add("P_SCOD_PROCESS", OracleDbType.Varchar2).Value = FormatHelper.Truncate(proceso, 200);
            cmd.Parameters.Add("P_SURL", OracleDbType.Varchar2).Value = FormatHelper.Truncate(url, 4000);
            cmd.Parameters.Add("P_SJSON", OracleDbType.Clob).Value = (object)parametros ?? DBNull.Value;
            cmd.Parameters.Add("P_SRESULT", OracleDbType.Varchar2).Value = FormatHelper.Truncate(resultados, 4000);
            cmd.Parameters.Add("P_NID_PROC", OracleDbType.Varchar2).Value = FormatHelper.Truncate(nid_proc, 30);

            cn.Open();
            cmd.ExecuteNonQuery();
        }
        catch (Exception ex)
        {
            LogControl.save(logTag, $"{errorPrefix}{ex}", "3");
        }
    }

    public void UpdStatusComprobantesEPS(ComprobantesEpsBM request, int TIMES, int NSTATE)
    {
        try
        {
            using var cn = OracleDbHelper.CreateConnection();
            using var cmd = OracleDbHelper.CreateStoredProc(cn, $"{GenericProcedures.pkg_EPS}.UPD_STATUS_COMPROBANTES_EPS");

            cmd.Parameters.Add("P_NRECEIPT", OracleDbType.Varchar2).Value = request.NRECEIPT.ToString();
            cmd.Parameters.Add("P_NTIMES", OracleDbType.Int32).Value = TIMES + 1;
            cmd.Parameters.Add("P_NSTATE", OracleDbType.Int32).Value = NSTATE;

            cn.Open();
            cmd.ExecuteNonQuery();
        }
        catch (Exception ex)
        {
            LogControl.save("UpdStatusComprobantesEPS", $"Error BD UpdStatus - NRECEIPT: {request?.NRECEIPT} | {ex}", "3");
        }
    }

    public ErrorServiceVM ActualizarEstadoComprobantesEPS() =>
        EjecutarSpEstadoSimple(GenericProcedures.sp_ActualizarEstadoComprobante, "ErrorEnvioPolizas - 900_PreLimpieza", logFullException: false);

    public ErrorServiceVM RestaurarEstadoComprobantesEps() =>
        EjecutarSpEstadoSimple("SP_UPD_ESTADO_COMPROBANTES_EPS", "RestaurarEstadoComprobantesEps", logFullException: true);

    private static ErrorServiceVM EjecutarSpEstadoSimple(string spName, string logTag, bool logFullException)
    {
        var response = new ErrorServiceVM { P_NCODE = "0", P_SMESSAGE = "OK" };

        try
        {
            using var cn = OracleDbHelper.CreateConnection();
            using var cmd = OracleDbHelper.CreateStoredProc(cn, spName);

            var pCodErr = cmd.Parameters.Add("P_COD_ERR", OracleDbType.Int32, ParameterDirection.Output);
            var pSMessage = cmd.Parameters.Add("P_SMESSAGE", OracleDbType.Varchar2, 4000, null, ParameterDirection.Output);

            cn.Open();
            cmd.ExecuteNonQuery();

            response.P_NCODE = OracleDbHelper.GetOutputString(pCodErr, "0");
            response.P_SMESSAGE = OracleDbHelper.GetOutputString(pSMessage);
        }
        catch (Exception ex)
        {
            response.P_NCODE = "1";
            response.P_SMESSAGE = ex.Message;
            LogControl.save(logTag, logFullException ? ex.ToString() : ex.Message, "3");
        }

        return response;
    }

    public async Task<ErrorServiceVM> SendDataEPS(EPSJobVM policyJobVM, int tipo = 0)
    {
        var response = new ErrorServiceVM();
        if (policyJobVM is null || policyJobVM.NIDHEADERPROC <= 0)
            return response;

        try
        {
            var data = new EPSSavePolicyBM
            {
                P_NIDHEADERPROC = policyJobVM.NIDHEADERPROC.ToString(),
                P_NRESEND = policyJobVM.NRESEND
            };

            response = await EjecutarSavePolicyInterno(data, null, tipo).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            LogControl.save(LOG_TIMEOUT_ERR, $"Fallo Silencioso EPS - CABECERA: {policyJobVM.NIDHEADERPROC} | Detalle: {ex}", "3");
            InsLogAuthEps(0, "03 - Excepción Silenciosa SavePolicy", "WSKuntur/PolicyManager/SavePolicyEPS", ex.Message, null, policyJobVM.NIDHEADERPROC.ToString());
        }

        return response;
    }

    private async Task<ErrorServiceVM> EjecutarSavePolicyInterno(EPSSavePolicyBM data, Action accionPostGuardado, int tipo = 0)
    {
        if (data is null || string.IsNullOrWhiteSpace(data.P_NIDHEADERPROC))
        {
            const string msgErr = "RequestProtecta es nulo o inválido";
            LogControl.save("EjecutarSavePolicyInterno - ValidacionRequest", $"NIDHEADERPROC: {data?.P_NIDHEADERPROC ?? "NULL"} | {msgErr}", "3");
            return new ErrorServiceVM { P_NCODE = "1", P_SMESSAGE = msgErr };
        }

        long idHeaderProc = Convert.ToInt64(data.P_NIDHEADERPROC);
        var dataSalud = getDataSalud(data);

        if (dataSalud.P_NCODE != "0" || dataSalud.dataList is not { Count: > 0 })
        {
            ActualizarEstadoTransacEps(idHeaderProc, 3, tipo);
            string msgErr = dataSalud.P_SMESSAGE ?? "No se encontró información de salud en BD";
            LogControl.save("EjecutarSavePolicyInterno - DataSalud", $"NIDHEADERPROC: {idHeaderProc} | Code: {dataSalud.P_NCODE} | {msgErr}", "3");
            return new ErrorServiceVM { P_NCODE = "1", P_SMESSAGE = msgErr };
        }

        var item = dataSalud.dataList[0];
        string transaccion = MapTipoTransaccion(item.P_NTRANSAC);
        var dataEPS = ConstruirDataTransaccion(item);

        if (dataEPS is null)
        {
            ActualizarEstadoTransacEps(idHeaderProc, 3, tipo);
            const string msgErr = "Hubo un error al construir la estructura JSON para la EPS";
            LogControl.save("EjecutarSavePolicyInterno - ConstruirJSON", $"NIDHEADERPROC: {idHeaderProc} | Transac: {item.P_NTRANSAC} | {msgErr}", "3");
            return new ErrorServiceVM { P_NCODE = "1", P_SMESSAGE = msgErr };
        }

        try
        {
            var resultEPS = data.P_NRESEND is 0 or 2
                ? await InvocarServicioEPS(dataEPS, transaccion).ConfigureAwait(false)
                : data.P_DATA_RESEND;

            if (resultEPS is null)
            {
                ActualizarEstadoTransacEps(idHeaderProc, 3, tipo);
                const string msgErr = "No se obtuvo respuesta de la EPS";
                LogControl.save("EjecutarSavePolicyInterno - InvocarEPS", $"NIDHEADERPROC: {idHeaderProc} | {msgErr}", "3");
                return new ErrorServiceVM { P_NCODE = "1", P_SMESSAGE = msgErr };
            }

            var responseBg = ProcesarRespuestaEPS(item, dataEPS, resultEPS, transaccion);
            int estadoFinal = responseBg.P_NCODE == "0" ? 2 : 3;

            ActualizarEstadoTransacEps(idHeaderProc, estadoFinal, tipo);

            if (estadoFinal == 2)
            {
                try
                {
                    FinalizardocumentosEPS(idHeaderProc);
                }
                catch (Exception exFin)
                {
                    LogControl.save("FinalizardocumentosEPS", $"Fallo al finalizar docs (Cabecera: {idHeaderProc}) | {exFin.Message}", "3");
                }

                accionPostGuardado?.Invoke();
            }

            return responseBg;
        }
        catch (Exception ex)
        {
            ActualizarEstadoTransacEps(idHeaderProc, 3, tipo);
            LogControl.save("SavePolicyEPS - Excepción Fatal", $"NIDHEADERPROC: {idHeaderProc} | {ex}", "3");

            try
            {
                InsertLog(0, "03 - Excepción SavePolicyEPS", GetParamConfig("urlEmisionEPS_SCTR"), ex.Message, null, idHeaderProc.ToString());
            }
            catch { }

            return new ErrorServiceVM { P_NCODE = "1", P_SMESSAGE = "Error interno durante la transmisión: " + ex.Message };
        }
    }

    private ErrorServiceVM ProcesarRespuestaEPS(DataPolicyVM item, dataTransaccion dataEPS, Response_EPS_Transaccion resultEPS, string transaction)
    {
        if (!resultEPS.success)
        {
            insertErrorEPS(item.P_NID_COTIZACION, JsonConvert.SerializeObject(resultEPS), item.P_NID_PROC_EPS, item.P_NID_PROC);
            return new ErrorServiceVM { P_NCODE = "1", P_SMESSAGE = resultEPS.message };
        }

        try
        {
            long policyId = Convert.ToInt64(item.P_NPOLICY);
            string idProc = item.P_NCOT_MIXTA == "1" ? item.P_NID_PROC_EPS : item.P_NID_PROC;

            insert_policy_EPS(policyId, resultEPS.data.idContrato, idProc, $"SE REALIZO LA {transaction} CORRECTAMENTE");

            if (resultEPS.data.documentos is { Count: > 0 })
            {
                int cotizacionId = Convert.ToInt32(item.P_NID_COTIZACION);
                int transacId = Convert.ToInt32(item.P_NTRANSAC);

                var documentos = resultEPS.data.documentos.ConvertAll(d => new Ins_Documentacion_EPS
                {
                    P_NID_PROC_EPS = item.P_NID_PROC,
                    P_NBRANCH = 77,
                    P_NPRODUCT = 2,
                    P_NID_COTIZACION = cotizacionId,
                    P_NPOLICY = policyId,
                    P_ID_DOCUMENTO = d.idDocumento,
                    P_DES_DOCUMENTO = d.nombreDocumento,
                    P_NSTATE = 1,
                    P_MENSAJE_IMP = "TRABAJO INSERTADO",
                    P_NTYPE_TRANSAC = transacId
                });

                Insert_Documentos_EPS(documentos);

                var firstDoc = documentos[0];
                UPD_TRX_CARGA_DEFINITIVA(firstDoc);
                InsertarGeneracionDocumentosEps(firstDoc);
            }

            return new ErrorServiceVM { P_NCODE = "0", P_SMESSAGE = "Se realizó correctamente el envío a la EPS" };
        }
        catch (Exception ex)
        {
            LogControl.save("ProcesarRespuestaEPS", ex.ToString(), "3");
            insertErrorEPS(item.P_NID_COTIZACION, ex.Message, item.P_NID_PROC_EPS, item.P_NID_PROC);
            return new ErrorServiceVM { P_NCODE = "1", P_SMESSAGE = "Error al registrar la respuesta de la EPS en base de datos: " + ex.Message };
        }
    }

    public ErrorCode InsertarGeneracionDocumentosEps(Ins_Documentacion_EPS request)
    {
        var response = new ErrorCode();

        try
        {
            using var cn = OracleDbHelper.CreateConnection();
            using var cmd = OracleDbHelper.CreateStoredProc(cn, $"{GenericProcedures.pkg_EPS}.SP_INS_EPS_DOCUMENTOS_GENERAR");

            cmd.Parameters.Add("P_NID_COTIZACION", OracleDbType.Int64, request.P_NID_COTIZACION, ParameterDirection.Input);
            cmd.Parameters.Add("P_NBRANCH", OracleDbType.Int64, request.P_NBRANCH, ParameterDirection.Input);
            cmd.Parameters.Add("P_NPRODUCT", OracleDbType.Int64, request.P_NPRODUCT, ParameterDirection.Input);
            cmd.Parameters.Add("P_NID_PROC", OracleDbType.Varchar2, request.P_NID_PROC_EPS ?? string.Empty, ParameterDirection.Input);
            cmd.Parameters.Add("P_NPOLICY", OracleDbType.Int64, request.P_NPOLICY, ParameterDirection.Input);
            cmd.Parameters.Add("P_NTYPETRANSAC", OracleDbType.Varchar2, request.P_NTYPE_TRANSAC.ToString(), ParameterDirection.Input);

            var pCodErr = cmd.Parameters.Add("P_COD_ERR", OracleDbType.Int64, ParameterDirection.Output);
            var pMessage = cmd.Parameters.Add("P_MESSAGE", OracleDbType.Varchar2, 4000, null, ParameterDirection.Output);

            cn.Open();
            cmd.ExecuteNonQuery();

            response.P_COD_ERR = OracleDbHelper.GetOutputInt(pCodErr);
            response.P_MESSAGE = OracleDbHelper.GetOutputString(pMessage);
        }
        catch (Exception ex)
        {
            response.P_COD_ERR = 1;
            response.P_MESSAGE = ex.Message;
            LogControl.save("InsertarGeneracionDocumentosEps", ex.ToString(), "3");
        }

        return response;
    }

    public SalidadPolizaEmit UPD_TRX_CARGA_DEFINITIVA(Ins_Documentacion_EPS request)
    {
        var response = new SalidadPolizaEmit();

        try
        {
            using var cn = OracleDbHelper.CreateConnection();
            using var cmd = OracleDbHelper.CreateStoredProc(cn, $"{GenericProcedures.pkg_EPS}.UPD_TRX_CARGA_DEFINITIVA_EPS");

            cmd.Parameters.Add("P_NBRANCH", OracleDbType.Int64, request.P_NBRANCH, ParameterDirection.Input);
            cmd.Parameters.Add("P_NPRODUCT", OracleDbType.Int64, request.P_NPRODUCT, ParameterDirection.Input);
            cmd.Parameters.Add("P_NID_COTIZACION", OracleDbType.Int64, request.P_NID_COTIZACION, ParameterDirection.Input);
            cmd.Parameters.Add("P_NPOLICY", OracleDbType.Int64, request.P_NPOLICY, ParameterDirection.Input);
            cmd.Parameters.Add("P_NTYPE_TRANSAC", OracleDbType.Int64, request.P_NTYPE_TRANSAC, ParameterDirection.Input);
            cmd.Parameters.Add("P_NID_PROC", OracleDbType.Varchar2, request.P_NID_PROC_EPS, ParameterDirection.Input);

            var pCodErr = cmd.Parameters.Add("P_NCODE", OracleDbType.Int32, ParameterDirection.Output);
            var pMessage = cmd.Parameters.Add("P_MESSAGE", OracleDbType.Varchar2, 4000, null, ParameterDirection.Output);

            cn.Open();
            cmd.ExecuteNonQuery();

            response.P_COD_ERR = OracleDbHelper.GetOutputInt(pCodErr);
            response.P_MESSAGE = OracleDbHelper.GetOutputString(pMessage);
        }
        catch (Exception ex)
        {
            response.P_COD_ERR = 1;
            response.P_MESSAGE = ex.Message;
            LogControl.save("UPD_TRX_CARGA_DEFINITIVA", ex.ToString(), "3");
        }

        return response;
    }

    public poliza_eps_sctr Ins_Documentos_EPS(Ins_Documentacion_EPS insDocEPSList)
    {
        using var cn = OracleDbHelper.CreateConnection();
        cn.Open();
        return InsDocumentoEpsInternal(cn, insDocEPSList);
    }

    private static void Insert_Documentos_EPS(List<Ins_Documentacion_EPS> insDocEPSList)
    {
        if (insDocEPSList is not { Count: > 0 })
            return;

        using var cn = OracleDbHelper.CreateConnection();
        cn.Open();

        foreach (var docEPS in insDocEPSList)
            InsDocumentoEpsInternal(cn, docEPS);
    }

    private static poliza_eps_sctr InsDocumentoEpsInternal(OracleConnection cn, Ins_Documentacion_EPS doc)
    {
        var response = new poliza_eps_sctr();

        try
        {
            using var cmd = OracleDbHelper.CreateStoredProc(cn, $"{GenericProcedures.pkg_EPS}.SP_INS_DOCUMENTO_EPS");

            cmd.Parameters.Add("P_NID_PROC_EPS", OracleDbType.Varchar2, doc.P_NID_PROC_EPS, ParameterDirection.Input);
            cmd.Parameters.Add("P_NBRANCH", OracleDbType.Int64, doc.P_NBRANCH, ParameterDirection.Input);
            cmd.Parameters.Add("P_NPRODUCT", OracleDbType.Int64, doc.P_NPRODUCT, ParameterDirection.Input);
            cmd.Parameters.Add("P_NID_COTIZACION", OracleDbType.Int64, doc.P_NID_COTIZACION, ParameterDirection.Input);
            cmd.Parameters.Add("P_NPOLICY", OracleDbType.Int64, doc.P_NPOLICY, ParameterDirection.Input);
            cmd.Parameters.Add("P_ID_DOCUMENTO", OracleDbType.Int64, doc.P_ID_DOCUMENTO, ParameterDirection.Input);
            cmd.Parameters.Add("P_DES_DOCUMENTO", OracleDbType.Varchar2, FormatHelper.Truncate(doc.P_DES_DOCUMENTO, 100), ParameterDirection.Input);
            cmd.Parameters.Add("P_NSTATE", OracleDbType.Int64, doc.P_NSTATE, ParameterDirection.Input);
            cmd.Parameters.Add("P_MENSAJE_IMP", OracleDbType.Varchar2, doc.P_MENSAJE_IMP, ParameterDirection.Input);

            var pNCode = cmd.Parameters.Add("P_NCODE", OracleDbType.Int32, ParameterDirection.Output);
            var pMessage = cmd.Parameters.Add("P_MESSAGE", OracleDbType.Varchar2, 4000, null, ParameterDirection.Output);

            cmd.ExecuteNonQuery();

            response.P_NCODE = OracleDbHelper.GetOutputInt(pNCode);
            response.P_MESSAGE = OracleDbHelper.GetOutputString(pMessage);
        }
        catch (Exception ex)
        {
            response.P_NCODE = 1;
            response.P_MESSAGE = ex.ToString();
            LogControl.save("Ins_Documentos_EPS", ex.ToString(), "3");
        }

        return response;
    }

    public ErrorCode insertErrorEPS(string cotizacion, string json, string nid_proc_epc, string nid_proc_sctr)
    {
        var response = new ErrorCode();

        try
        {
            using var cn = OracleDbHelper.CreateConnection();
            using var cmd = OracleDbHelper.CreateStoredProc(cn, $"{GenericProcedures.pkg_EPS}.SP_UDP_JSON_RELANZAR_EPS");

            cmd.Parameters.Add("P_NID_COTIZACION", OracleDbType.Int32, cotizacion, ParameterDirection.Input);
            cmd.Parameters.Add("P_SJSON", OracleDbType.Clob, json, ParameterDirection.Input);
            cmd.Parameters.Add("P_NID_PROC_EPS", OracleDbType.Varchar2, nid_proc_epc, ParameterDirection.Input);
            cmd.Parameters.Add("P_NID_PROC_SCTR", OracleDbType.Varchar2, nid_proc_sctr, ParameterDirection.Input);

            var pNCode = cmd.Parameters.Add("P_COD_ERR", OracleDbType.Int32, ParameterDirection.Output);
            var pSMessage = cmd.Parameters.Add("P_MESSAGE", OracleDbType.Varchar2, 4000, null, ParameterDirection.Output);

            cn.Open();
            cmd.ExecuteNonQuery();

            response.P_COD_ERR = OracleDbHelper.GetOutputInt(pNCode);
            response.P_MESSAGE = OracleDbHelper.GetOutputString(pSMessage);
        }
        catch (Exception ex)
        {
            response.P_COD_ERR = 1;
            response.P_MESSAGE = ex.Message;
            LogControl.save("insertErrorEPS", ex.ToString(), "3");
        }

        return response;
    }

    public int insert_policy_EPS(long poliza_sctr, long poliza_eps, string nid_proc_eps, string mensaje)
    {
        try
        {
            using var cn = OracleDbHelper.CreateConnection();
            using var cmd = OracleDbHelper.CreateStoredProc(cn, $"{GenericProcedures.pkg_EPS}.SP_UDP_POLIZA_EPS");

            cmd.Parameters.Add("P_NPOLICY_SCTR", OracleDbType.Int64, poliza_sctr, ParameterDirection.Input);
            cmd.Parameters.Add("P_NPOLICY_EPS", OracleDbType.Int64, poliza_eps, ParameterDirection.Input);
            cmd.Parameters.Add("P_NID_PROC_EPS", OracleDbType.Varchar2, nid_proc_eps, ParameterDirection.Input);
            cmd.Parameters.Add("P_MENSAJE", OracleDbType.Varchar2, mensaje, ParameterDirection.Input);

            var pCodErr = cmd.Parameters.Add("P_NCODE", OracleDbType.Int64, ParameterDirection.Output);

            cn.Open();
            cmd.ExecuteNonQuery();

            return OracleDbHelper.GetOutputInt(pCodErr);
        }
        catch (Exception ex)
        {
            LogControl.save("insert_policy_EPS", ex.ToString(), "3");
            return 1;
        }
    }

    private async Task<Response_EPS_Transaccion> InvocarServicioEPS(dataTransaccion dataEPS, string transaccion)
    {
        string uriEmision = GetParamConfig("urlEmisionEPS_SCTR");
        string json = JsonConvert.SerializeObject(dataEPS);
        long.TryParse(dataEPS.codigoCotizacion, out long nidCotizacion);

        InsertLog(nidCotizacion, $"01 - SE ENVIA JSON A EPS - {transaccion}", uriEmision, json, null, dataEPS.codigoProceso);

        return await invocarServicio_EPS_TRA(dataEPS.codigoCotizacion, json, transaccion, dataEPS.codigoProceso).ConfigureAwait(false);
    }

    public List<EPSJobVM> GetManagementEPS(int tipo)
    {
        List<EPSJobVM> jobsList = [];

        try
        {
            using var cn = OracleDbHelper.CreateConnection();
            using var cmd = OracleDbHelper.CreateStoredProc(cn, GenericProcedures.sp_RelanzarEPS);

            cmd.Parameters.Add("P_NIDHEADERPROC", OracleDbType.Int64, DBNull.Value, ParameterDirection.Input);
            cmd.Parameters.Add("P_TIPO", OracleDbType.Int32, tipo, ParameterDirection.Input);
            cmd.Parameters.Add("P_NUSERCODE", OracleDbType.Int32, DBNull.Value, ParameterDirection.Input);
            cmd.Parameters.Add("P_COD_ERR", OracleDbType.Int32, ParameterDirection.Output);
            cmd.Parameters.Add("P_SMESSAGE", OracleDbType.Varchar2, 4000, null, ParameterDirection.Output);
            var pSJson = cmd.Parameters.Add("P_SJSON", OracleDbType.Clob, ParameterDirection.Output);
            cmd.Parameters.Add("P_NTYPE_TRANSAC", OracleDbType.Int32, ParameterDirection.Output);
            cmd.Parameters.Add("C_TABLE", OracleDbType.RefCursor, ParameterDirection.Output);

            cn.Open();
            using var reader = cmd.ExecuteReader();
            using var _clob = pSJson.Value as IDisposable;

            while (reader.Read())
                jobsList.Add(new EPSJobVM { NIDHEADERPROC = OracleDbHelper.ReadInt64(reader, "NIDHEADERPROC") });
        }
        catch (Exception ex)
        {
            LogControl.save("GetManagementEPSTipo11", ex.ToString(), "3");
            jobsList.Clear();
        }

        return jobsList;
    }

    public DataPolicyEPSVM getDataSalud(EPSSavePolicyBM data)
    {
        var response = new DataPolicyEPSVM();

        try
        {
            using var connection = OracleDbHelper.CreateConnection();
            using var command = OracleDbHelper.CreateStoredProc(connection, GenericProcedures.sp_GetDataSalud);

            command.Parameters.Add("P_NIDHEADERPROC", OracleDbType.Int32).Value = data.P_NIDHEADERPROC;
            command.Parameters.Add("P_NRESEND", OracleDbType.Int32).Value = data.P_NRESEND;
            var pNCode = command.Parameters.Add("P_NCODE", OracleDbType.Int32, ParameterDirection.Output);
            var pSMessage = command.Parameters.Add("P_SMESSAGE", OracleDbType.Varchar2, 4000, null, ParameterDirection.Output);
            var cTable = command.Parameters.Add("C_TABLE", OracleDbType.RefCursor, ParameterDirection.Output);

            connection.Open();
            command.ExecuteNonQuery();

            response.P_NCODE = OracleDbHelper.GetOutputString(pNCode, "1");
            response.P_SMESSAGE = OracleDbHelper.GetOutputString(pSMessage);

            if (response.P_NCODE == "0" && cTable.Value is OracleRefCursor { IsNull: false } refCursor)
            {
                using (refCursor)
                using (var reader = refCursor.GetDataReader())
                {
                    response.dataList ??= [];
                    while (reader.Read())
                    {
                        response.dataList.Add(new DataPolicyVM
                        {
                            P_NID_COTIZACION = OracleDbHelper.ReadString(reader, "NID_COTIZACION"),
                            P_NID_PROC = OracleDbHelper.ReadString(reader, "NID_PROC"),
                            P_NPOLICY = OracleDbHelper.ReadString(reader, "NPOLICY"),
                            P_FECHA_PAGO = OracleDbHelper.ReadString(reader, "FECHA_PAGO"),
                            P_DSTARTDATE_ASE = OracleDbHelper.ReadDateString(reader, "DSTARTDATE_ASE", "dd/MM/yyyy"),
                            P_DEXPIRDAT_ASE = OracleDbHelper.ReadDateString(reader, "DEXPIRDAT_ASE", "dd/MM/yyyy"),
                            P_DEFFECDATE = OracleDbHelper.ReadDateString(reader, "DEFFECDATE", "dd/MM/yyyy"),
                            P_DEXPIRDAT = OracleDbHelper.ReadDateString(reader, "DEXPIRDAT", "dd/MM/yyyy"),
                            P_SDELIMITER = OracleDbHelper.ReadString(reader, "DELIMITACION"),
                            P_NCURRENCY = OracleDbHelper.ReadString(reader, "NCURRENCY"),
                            P_NPAYFREQ = OracleDbHelper.ReadString(reader, "NPAYFREQ"),
                            P_NTIP_RENOV = OracleDbHelper.ReadString(reader, "NTIP_RENOV"),
                            P_FORMA_PAGO = OracleDbHelper.ReadString(reader, "FORMA_PAGO"),
                            P_FACT_ANT = OracleDbHelper.ReadString(reader, "FACT_ANT"),
                            P_FACT_MES_VENC = OracleDbHelper.ReadString(reader, "FACT_MES_VENC"),
                            P_NTRANSAC = OracleDbHelper.ReadString(reader, "NTYPE_TRANSAC"),
                            P_FECHA_TRANSACCION = OracleDbHelper.ReadDateString(reader, "FECHA_TRANSACCION", "dd/MM/yyyy"),
                            P_NUSERCODE = OracleDbHelper.ReadString(reader, "NUSER_CODE"),
                            P_NPREM_MINIMA = OracleDbHelper.ReadString(reader, "NPREMIUM_MIN_AU", "0"),
                            P_NAMO_AFEC = OracleDbHelper.ReadString(reader, "NAMO_AFEC", "0"),
                            P_NIVA = OracleDbHelper.ReadString(reader, "NIVA", "0"),
                            P_NDE = OracleDbHelper.ReadString(reader, "NDE", "0"),
                            P_NAMOUNT = OracleDbHelper.ReadString(reader, "NAMOUNT", "0"),
                            P_SCOD_CIP = OracleDbHelper.ReadString(reader, "COD_CIP"),
                            P_SLOCATION = OracleDbHelper.ReadString(reader, "SSEDE"),
                            P_NCOT_MIXTA = OracleDbHelper.ReadString(reader, "NCOT_MIXTA"),
                            P_NID_PROC_EPS = OracleDbHelper.ReadString(reader, "NID_PROC_EPS"),
                            P_TIPO_FACT = OracleDbHelper.ReadString(reader, "TIPO_FACT")
                        });
                    }
                }
            }
        }
        catch (Exception ex)
        {
            response.P_NCODE = "1";
            response.P_SMESSAGE = "Error al obtener datos de Oracle: " + ex.Message;
            LogControl.save("getDataSalud", ex.ToString(), "3");
        }

        return response;
    }

    public void ActualizarEstadoTransacEps(long idHeaderProc, int estado, int tipo = 0)
    {
        try
        {
            using var connection = OracleDbHelper.CreateConnection();
            string sql = (tipo, estado) switch
            {
                (1, 2) => "UPDATE TBL_PD_COT_TRANSAC SET TRANSAC_EPS = 2 WHERE NIDHEADERPROC = :p_cabecera",
                (1, _) => """
                          UPDATE TBL_PD_COT_TRANSAC
                             SET TRANSAC_EPS = CASE
                                                 WHEN TRANSAC_EPS = 95 THEN 5
                                                 WHEN TRANSAC_EPS = 96 THEN 6
                                                 WHEN TRANSAC_EPS = 97 THEN 7
                                                 WHEN TRANSAC_EPS = 99 THEN 5
                                                 WHEN NVL(TRANSAC_EPS, 0) < 5 THEN 5
                                                 WHEN TRANSAC_EPS = 5 THEN 6
                                                 ELSE 7
                                               END
                           WHERE NIDHEADERPROC = :p_cabecera
                          """,
                _ => "UPDATE TBL_PD_COT_TRANSAC SET TRANSAC_EPS = :p_estado WHERE NIDHEADERPROC = :p_cabecera"
            };

            using var command = new OracleCommand(sql, connection) { BindByName = true };
            if (tipo != 1)
                command.Parameters.Add("p_estado", OracleDbType.Int32).Value = estado;

            command.Parameters.Add("p_cabecera", OracleDbType.Int64).Value = idHeaderProc;

            connection.Open();
            command.ExecuteNonQuery();
        }
        catch (Exception ex)
        {
            LogControl.save("ActualizarEstadoTransacEps", $"No se pudo cambiar el estado a {estado} (Tipo {tipo}) para la cabecera {idHeaderProc}. Detalle: {ex.Message}", "3");
        }
    }

    private static string MapTipoTransaccion(string tipoTransaccion) => tipoTransaccion switch
    {
        "1" => "EMISION",
        "2" => "INCLUSION",
        "3" => "EXCLUSION",
        "4" => "RENOVACION",
        "5" => "NETEO",
        "6" => "REVERSO",
        "7" => "ANULACIÓN",
        "8" => "ENDOSO",
        "9" => "GEN. FACTURACION",
        "11" => "DECLARACION",
        _ => "EMISION"
    };

    private dataTransaccion ConstruirDataTransaccion(DataPolicyVM item)
    {
        try
        {
            string actFact = GetParamConfig("ACT_FACTURACION");
            bool regulaMesVencido = item.P_FACT_MES_VENC == "1";
            bool requiereDetalle = item.P_NTRANSAC is not ("6" or "7");

            return new dataTransaccion
            {
                codigoCotizacion = item.P_NID_COTIZACION,
                codigoProceso = item.P_NID_PROC,
                codigoContrato = item.P_NPOLICY,
                fechaVencimientoPago = GetFechaPago(item.P_NID_COTIZACION),
                fechaEfectoAseguradoRecibo = FormatHelper.FormatearFechaIso(item.P_DSTARTDATE_ASE),
                fechaExpiracionAseguradoRecibo = FormatHelper.FormatearFechaIso(item.P_DEXPIRDAT_ASE),
                fechaEfectoPoliza = FormatHelper.FormatearFechaIso(item.P_DEFFECDATE),
                fechaExpiracionPoliza = FormatHelper.FormatearFechaIso(item.P_DEXPIRDAT),
                asignacionActividadAltoRiesgo = item.P_SDELIMITER == "1",
                codigoMoneda = item.P_NCURRENCY,
                codigoFrecuenciaPago = item.P_NTIP_RENOV,
                codigoFrecuenciaRenovacion = item.P_NPAYFREQ,
                codigoFormaPago = item.P_FORMA_PAGO,
                asignacionFacturacionAnticipada = item.P_FACT_ANT == "1",
                asignacionRegulaMesVencido = regulaMesVencido,
                tipoFacturacionRMV = actFact == "1" && int.TryParse(item.P_TIPO_FACT, out int tipoFact)
                    ? tipoFact
                    : (regulaMesVencido ? 1 : 0),
                codigoTipoTransaccion = item.P_NTRANSAC,
                fechaTransaccion = FormatHelper.FormatearFechaIso(item.P_FECHA_TRANSACCION),
                codigoUsuarioRegistro = item.P_NUSERCODE,
                primaMinimaAutorizada = FormatHelper.ParseDecimalInvariante(item.P_NPREM_MINIMA),
                primaComercial = FormatHelper.ParseDecimalInvariante(item.P_NAMO_AFEC),
                igv = FormatHelper.ParseDecimalInvariante(item.P_NIVA),
                derechoEmision = item.P_NTRANSAC == "5" ? 0m : FormatHelper.ParseDecimalInvariante(item.P_NDE),
                primaTotal = FormatHelper.ParseDecimalInvariante(item.P_NAMOUNT),
                cipPagoEfectivo = item.P_SCOD_CIP,
                sede = item.P_SLOCATION,
                riesgos = requiereDetalle ? GetRiesgos(item.P_NID_COTIZACION, item.P_NID_PROC) : null,
                asegurados = requiereDetalle ? GetAsegurados(item.P_NID_PROC) : null
            };
        }
        catch (Exception ex)
        {
            LogControl.save("ConstruirDataTransaccion", ex.ToString(), "3");
            return null;
        }
    }

    public string GetFechaPago(string nid_cotizacion)
    {
        try
        {
            using var cn = OracleDbHelper.CreateConnection();
            using var cmd = OracleDbHelper.CreateStoredProc(cn, $"{GenericProcedures.pkg_EPS}.SP_GET_FECHA_PAGO_DIAS_CREDITO");

            cmd.Parameters.Add("P_NID_COTIZACION", OracleDbType.Int32, nid_cotizacion, ParameterDirection.Input);
            var pFechaPago = cmd.Parameters.Add("P_FECHA_PAGO", OracleDbType.Varchar2, 200, null, ParameterDirection.Output);

            cn.Open();
            cmd.ExecuteNonQuery();

            return FormatHelper.ParseFechaMultiFormatoIso(OracleDbHelper.GetOutputString(pFechaPago));
        }
        catch (Exception ex)
        {
            LogControl.save("GetFechaPago", ex.ToString(), "3");
            return null;
        }
    }

    public List<asegurados> GetAsegurados(string nid_proc)
    {
        List<asegurados> resultPackage = [];

        try
        {
            using var cn = OracleDbHelper.CreateConnection();
            using var cmd = OracleDbHelper.CreateStoredProc(cn, $"{GenericProcedures.pkg_EPS}.SP_GET_ASEGURADOS");

            cmd.Parameters.Add("P_NID_PROC_EPS", OracleDbType.Varchar2, nid_proc, ParameterDirection.Input);
            cmd.Parameters.Add("C_TABLE", OracleDbType.RefCursor, ParameterDirection.Output);

            cn.Open();
            using var odr = cmd.ExecuteReader();

            while (odr.Read())
            {
                string sexo = OracleDbHelper.ReadString(odr, "SSEXCLIEN");
                resultPackage.Add(new asegurados
                {
                    nombres = OracleDbHelper.ReadString(odr, "SFIRSTNAME"),
                    apellidoPaterno = OracleDbHelper.ReadString(odr, "SLASTNAME"),
                    apellidoMaterno = OracleDbHelper.ReadString(odr, "SLASTNAME2"),
                    codigoPlan = OracleDbHelper.ReadString(odr, "NMODULEC"),
                    codigoTipoDocumento = OracleDbHelper.ReadString(odr, "NIDDOC_TYPE"),
                    numeroDocumento = OracleDbHelper.ReadString(odr, "SIDDOC"),
                    fechaNacimiento = OracleDbHelper.ReadDateString(odr, "DBIRTHDAT", "yyyy-MM-dd"),
                    remuneracion = OracleDbHelper.ReadDecimal(odr, "NREMUNERACION"),
                    codigoUnicoCliente = OracleDbHelper.ReadString(odr, "SCLIENT"),
                    primaCobrada = OracleDbHelper.ReadDecimal(odr, "NPREMIUMN"),
                    igvCobrado = OracleDbHelper.ReadDecimal(odr, "NIGV"),
                    derechoEmisionCobrado = OracleDbHelper.ReadDecimal(odr, "NDE"),
                    primaBrutaCobrada = OracleDbHelper.ReadDecimal(odr, "NPREMIUM"),
                    codigoGenero = sexo == "3" ? "2" : sexo,
                    correoElectronico = OracleDbHelper.ReadString(odr, "SE_MAIL"),
                    codigoTipoTelefono = OracleDbHelper.ReadString(odr, "NPHONE_TYPE"),
                    telefono = OracleDbHelper.ReadString(odr, "SPHONE"),
                    codigoNeteo = OracleDbHelper.ReadString(odr, "NCOD_NETEO")
                });
            }
        }
        catch (Exception ex)
        {
            LogControl.save("GetAsegurados", ex.ToString(), "3");
        }

        return resultPackage;
    }

    public List<riesgos> GetRiesgos(string cod_cotizacion, string nid_proc)
    {
        List<riesgos> resultPackage = [];

        try
        {
            using var cn = OracleDbHelper.CreateConnection();
            using var cmd = OracleDbHelper.CreateStoredProc(cn, $"{GenericProcedures.pkg_EPS}.SP_GET_RIESGOS");

            cmd.Parameters.Add("P_NID_COTIZACION", OracleDbType.Varchar2, cod_cotizacion, ParameterDirection.Input);
            cmd.Parameters.Add("P_NID_PROC", OracleDbType.Varchar2, nid_proc, ParameterDirection.Input);
            cmd.Parameters.Add("C_TABLE", OracleDbType.RefCursor, ParameterDirection.Output);

            cn.Open();
            using var odr = cmd.ExecuteReader();

            while (odr.Read())
            {
                int trabajadores = OracleDbHelper.ReadInt32(odr, "NNUM_TRABAJADORES");
                if (trabajadores == 0)
                    continue;

                string modulo = OracleDbHelper.ReadString(odr, "NMODULEC");
                resultPackage.Add(new riesgos
                {
                    codigoProducto = OracleDbHelper.ReadString(odr, "NPRODUCT"),
                    codigoPlan = modulo,
                    codigoCategoria = modulo,
                    cantidadTrabajador = trabajadores,
                    planillaTotal = OracleDbHelper.ReadDecimal(odr, "NSUM_PREMIUM"),
                    tasaAutorizada = OracleDbHelper.ReadDecimal(odr, "NTASA_AUTOR")
                });
            }
        }
        catch (Exception ex)
        {
            LogControl.save("GetRiesgos", ex.ToString(), "3");
        }

        return resultPackage;
    }

    public async Task<AuthEPSResult> generarTokenEPS(string nid_cotizacion, string transaccion, string nid_proc)
    {
        string urlToken = GetParamConfig("urlTokenEPS_SCTR");
        string jsonCredentials = JsonConvert.SerializeObject(new
        {
            usuario = GetParamConfig("EPSUser"),
            clave = GetParamConfig("EPSoPwd")
        });

        long.TryParse(nid_cotizacion, out long cotizacionId);

        try
        {
            var httpResult = await HttpClientHelper.PostJsonAsync(urlToken, jsonCredentials).ConfigureAwait(false);

            if (!httpResult.IsSuccess || string.IsNullOrEmpty(httpResult.Content))
            {
                LogControl.save("invocarServicio_EPS - API EMI", httpResult.Content, "3");
                InsertLog(cotizacionId, $"02 - RESPUESTA TOKEN EPS [EPS ERROR] - {transaccion}", urlToken, $"No se genero Token del servicio EPS. Detalle: {httpResult.Content}", null, nid_proc);
                return null;
            }

            return JsonConvert.DeserializeObject<AuthEPSResult>(httpResult.Content);
        }
        catch (Exception ex)
        {
            LogControl.save("invocarServicio_EPS - API EMI Token", ex.ToString(), "3");
            InsertLog(cotizacionId, $"02 - RESPUESTA TOKEN EPS [EPS ERROR] - {transaccion}", urlToken, ex.Message, null, nid_proc);
            return null;
        }
    }

    public async Task<Response_EPS_Transaccion> invocarServicio_EPS_TRA(string cotizacion, string json, string transaccion, string nid_proc)
    {
        long.TryParse(cotizacion, out long nidCotizacion);

        try
        {
            var resultToken = await generarTokenEPS(cotizacion, transaccion, nid_proc).ConfigureAwait(false);
            return resultToken is not null
                ? await generarEnvioDataEPS(resultToken, json, transaccion, nid_proc, cotizacion).ConfigureAwait(false)
                : new Response_EPS_Transaccion();
        }
        catch (Exception ex)
        {
            LogControl.save("invocarServicio_EPS - API EMI", ex.ToString(), "3");
            InsertLog(nidCotizacion, $"02 - RESPUESTAS EPS [MG ERROR] - {transaccion}", GetParamConfig("urlEmisionEPS_SCTR"), ex.ToString(), null, nid_proc);
            return null;
        }
    }

    private async Task<Response_EPS_Transaccion> generarEnvioDataEPS(AuthEPSResult resultToken, string json, string transaccion, string nid_proc, string cotizacion)
    {
        string urlEmision = GetParamConfig("urlEmisionEPS_SCTR");
        long.TryParse(cotizacion, out long cotizacionId);

        try
        {
            var httpResult = await HttpClientHelper.PostJsonAsync(urlEmision, json, resultToken.token).ConfigureAwait(false);

            if (string.IsNullOrEmpty(httpResult.Content))
            {
                InsertLog(cotizacionId, $"02 - RESPUESTA EPS [EPS ERROR] - {transaccion}", urlEmision, "Respuesta vacía del servidor", null, nid_proc);
                return null;
            }

            var response = JsonConvert.DeserializeObject<Response_EPS_Transaccion>(httpResult.Content);
            if (response is { success: true })
            {
                string urlToken = GetParamConfig("urlTokenEPS_SCTR");
                InsertLog(cotizacionId, $"02 - RESPUESTA EPS [EPS OK] - {transaccion}", urlEmision, httpResult.Content, null, nid_proc);
                LogControl.save("generarTransaccionEPS", $"{{\"cotizacion\": \"{cotizacion}\", \"mensaje\":  \"02 - Se recibe respuesta de EPS - Transaccion de Poliza\", \"url\": \"{urlToken}\", \"json\": {httpResult.Content} }}", "2", "EPS");
            }
            else
            {
                LogControl.save("invocarServicio_EPS - API EMI", response?.message ?? "Error desconocido en EPS", "3");
                InsertLog(cotizacionId, $"02 - RESPUESTA EPS [MG ERROR] - {transaccion}", urlEmision, httpResult.Content, null, nid_proc);
            }

            return response;
        }
        catch (Exception ex)
        {
            LogControl.save("invocarServicio_EPS - API EMI Envio", ex.ToString(), "3");
            InsertLog(cotizacionId, $"02 - RESPUESTA EPS [MG ERROR] - {transaccion}", urlEmision, ex.Message, null, nid_proc);
            return null;
        }
    }

    public ErrorServiceVM LiberarPolizasEpsAtascadas() =>
        EjecutarRelanzarEps(null, 9, "LiberarPolizasEpsAtascadas");

    public ErrorServiceVM FinalizardocumentosEPS(long nidheaderproc) =>
        EjecutarRelanzarEps(nidheaderproc, 10, "FinalizardocumentosEPS");

    private static ErrorServiceVM EjecutarRelanzarEps(long? nidHeaderProc, int tipo, string logTag)
    {
        var response = new ErrorServiceVM { P_NCODE = "0", P_SMESSAGE = "OK" };

        try
        {
            using var cn = OracleDbHelper.CreateConnection();
            using var cmd = OracleDbHelper.CreateStoredProc(cn, GenericProcedures.sp_RelanzarEPS);

            cmd.Parameters.Add("P_NIDHEADERPROC", OracleDbType.Int64, nidHeaderProc.HasValue ? nidHeaderProc.Value : DBNull.Value, ParameterDirection.Input);
            cmd.Parameters.Add("P_TIPO", OracleDbType.Int32, tipo, ParameterDirection.Input);
            cmd.Parameters.Add("P_NUSERCODE", OracleDbType.Int32, DBNull.Value, ParameterDirection.Input);

            var pCodErr = cmd.Parameters.Add("P_COD_ERR", OracleDbType.Int32, ParameterDirection.Output);
            var pSMessage = cmd.Parameters.Add("P_SMESSAGE", OracleDbType.Varchar2, 4000, null, ParameterDirection.Output);
            var pSJson = cmd.Parameters.Add("P_SJSON", OracleDbType.Clob, ParameterDirection.Output);
            cmd.Parameters.Add("P_NTYPE_TRANSAC", OracleDbType.Int32, ParameterDirection.Output);
            var cTable = cmd.Parameters.Add("C_TABLE", OracleDbType.RefCursor, ParameterDirection.Output);

            cn.Open();
            cmd.ExecuteNonQuery();

            using var _clob = pSJson.Value as IDisposable;
            using var _cursor = cTable.Value as IDisposable;

            response.P_NCODE = OracleDbHelper.GetOutputString(pCodErr, "0");
            response.P_SMESSAGE = OracleDbHelper.GetOutputString(pSMessage);
        }
        catch (Exception ex)
        {
            response.P_NCODE = "1";
            response.P_SMESSAGE = ex.Message;
            LogControl.save(logTag, ex.ToString(), "3");
        }

        return response;
    }
}