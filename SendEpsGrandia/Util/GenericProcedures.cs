namespace SendEpsGrandia.Util
{
    public sealed class GenericProcedures
    {
        private GenericProcedures() { }
        public static readonly string sp_ActualizarEstadoComprobante = "SP_UPD_ESTADO_COMPROBANTES_EPS";
        public static readonly string sp_RelanzarEPS = "SP_GET_RELANZAMIENTO_EPS";
        public static readonly string sp_InsertarLogAuth = "INS_TBL_PD_LOG_AUTH_SCTR";
        public static readonly string pkg_EPS = "PKG_PV_TRAT_EPS";
        public static readonly string sp_SendEPSJob = "SP_GET_PENDING_EPS_JOBS";
        public static readonly string sp_GetComprobantesJob = "SP_GET_COMPROBANTES_PENDIENTE_EPS";
        public static readonly string sp_Rea_Param_config = "SP_REA_PARAM_CONFIG";
        public static readonly string sp_GetDataSalud = "REA_DATA_SCTR_EPS_SEND";
    }
}
