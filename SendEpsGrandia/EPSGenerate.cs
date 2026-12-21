using SendEpsGrandia.Helpers;
using System.ComponentModel;
using System.Diagnostics;
using System.ServiceProcess;
using System.Timers;

namespace SendEpsGrandia;

[DesignerCategory("Code")]
public partial class EPSGenerate : ServiceBase
{
    private static readonly Lock _fatalLogLock = new();
    private static readonly string _fatalSeparator = new('-', 50);
    private static int _globalHandlersRegistered;

    private readonly SendDataEPSJobProcess _sendDataProcess = new();
    private readonly SendComprobantesEpsProcess _sendComprobantesProcess = new();
    private readonly RestaurarEstadosComprobantesEPS _restaurarEstadosProcess = new();
    private readonly LiberarPolizasEPS _liberarPolizasProcess = new();
    private readonly RelanzarEPSJobComprobante _relanzarProcess = new();

    private readonly SlotPool _sendDataSlot = new(1);
    private readonly SlotPool _sendComprobantesSlot = new(1);
    private readonly SlotPool _restaurarEstadosSlot = new(1);
    private readonly SlotPool _liberarPolizasSlot = new(1);
    private readonly SlotPool _relanzarSlot = new(1);

    private CancellationTokenSource _shutdownCts;
    private readonly List<Task> _schedulerTasks = [];

    public EPSGenerate()
    {
        InitializeComponent();

        if (Interlocked.Exchange(ref _globalHandlersRegistered, 1) == 0)
        {
            AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
            TaskScheduler.UnobservedTaskException += TaskScheduler_UnobservedTaskException;
        }
    }

    private static void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        string detail = e.ExceptionObject is Exception ex
            ? $"{ex.Message}\nStack Trace: {ex.StackTrace}"
            : e.ExceptionObject?.ToString() ?? "Excepción desconocida";

        LogError($"FATAL CRASH (UnhandledException): {detail}");

        if (e.IsTerminating)
            Environment.Exit(1);
    }

    private static void TaskScheduler_UnobservedTaskException(object sender, UnobservedTaskExceptionEventArgs e)
    {
        LogError($"FATAL CRASH (UnobservedTaskException): {e.Exception.Message}\nStack Trace: {e.Exception.StackTrace}");
        e.SetObserved();
    }

    protected override void OnStart(string[] args)
    {
        try
        {
            _shutdownCts = new CancellationTokenSource();
            _schedulerTasks.Clear();

            StartPeriodicJob("IntervalSendDataEPSJob", 10_000, () => OnTimerExecuteSendDataEPSJobProcess(this, null));
            StartPeriodicJob("IntervalSendComprobantesEPS", 10_000, () => OnTimerExecuteSendComprobantesEPSJobPrintProcess(this, null));
            StartPeriodicJob("IntervalRestaurarEstadosComprobanteEPS", 600_000, () => OnTimerExecuteRestaurarEstadosComprobanteEPSProcess(this, null));
            StartPeriodicJob("IntervalLiberarPolizasEPS", 900_000, () => OnTimerExecuteLiberarPolizasEPSProcess(this, null));
            StartPeriodicJob("IntervalRelanzarEPSComprobantes", 300_000, () => OnTimerExecuteRelanzarEPSComprobantesProcess(this, null));
        }
        catch (Exception ex)
        {
            LogError($"Error crítico en OnStart: {ex}");
        }
    }

    protected override void OnStop()
    {
        try
        {
            _shutdownCts?.Cancel();

            if (_schedulerTasks.Count > 0)
                Task.WhenAll(_schedulerTasks).Wait(TimeSpan.FromSeconds(5));
        }
        catch (Exception ex)
        {
            LogError($"Error en OnStop: {ex}");
        }
        finally
        {
            _schedulerTasks.Clear();
            _shutdownCts?.Dispose();
            _shutdownCts = null;
        }
    }

    private void StartPeriodicJob(string configKey, int defaultIntervalMs, Action triggerAction)
    {
        int intervalMs = FormatHelper.ParsePositiveInt(ELog.obtainConfig(configKey), defaultIntervalMs);
        var token = _shutdownCts.Token;

        var loopTask = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(intervalMs));
            try
            {
                while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false))
                    triggerAction();
            }
            catch (OperationCanceledException)
            {
                // Detención controlada del servicio en OnStop
            }
            catch (Exception ex)
            {
                LogError($"Error en bucle periódico ({configKey}): {ex}");
            }
        }, token);

        _schedulerTasks.Add(loopTask);
    }

    public void OnTimerExecuteSendDataEPSJobProcess(object sender, ElapsedEventArgs args)
    {
        _sendDataSlot.TryDispatch(
            () => _sendDataProcess.ExecuteProcess(),
            ex => LogError($"Error Timer SendDataEPS: {ex}"));
    }

    public void OnTimerExecuteSendComprobantesEPSJobPrintProcess(object sender, ElapsedEventArgs args)
    {
        _sendComprobantesSlot.TryDispatch(
            () => _sendComprobantesProcess.ExecuteProcess(),
            ex => LogError($"Error Timer ComprobantesEPS: {ex}"));
    }

    public void OnTimerExecuteRestaurarEstadosComprobanteEPSProcess(object sender, ElapsedEventArgs args)
    {
        _restaurarEstadosSlot.TryDispatch(
            () => _restaurarEstadosProcess.ExecuteProcess(),
            ex => LogError($"Error Timer RestaurarEstados: {ex}"));
    }

    public void OnTimerExecuteLiberarPolizasEPSProcess(object sender, ElapsedEventArgs args)
    {
        _liberarPolizasSlot.TryDispatch(
            () => _liberarPolizasProcess.ExecuteProcess(),
            ex => LogError($"Error Timer LiberarPolizas: {ex}"));
    }

    public void OnTimerExecuteRelanzarEPSComprobantesProcess(object sender, ElapsedEventArgs args)
    {
        var token = _shutdownCts?.Token ?? CancellationToken.None;
        _relanzarSlot.TryDispatch(
            () => _relanzarProcess.ExecuteProcessAsync(token),
            ex => LogError($"Error Timer RelanzarEPS: {ex}"));
    }

    private static void LogError(string message)
    {
        try
        {
            LogControl.save("ManejadorExcepciones", message, "3");
        }
        catch { }

        try
        {
            EventLog.WriteEntry("SendEPSGrandia", message, EventLogEntryType.Error);
        }
        catch { }

        try
        {
            string basePath = ELog.obtainConfig("pathLog");
            if (string.IsNullOrWhiteSpace(basePath))
                return;

            string fatalFolder = Path.Combine(basePath, "FATAL_CRASH");
            string logFilePath = Path.Combine(fatalFolder, "SendEPSGrandia_Fatal.txt");

            lock (_fatalLogLock)
            {
                Directory.CreateDirectory(fatalFolder);
                File.AppendAllText(
                    logFilePath,
                    $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}{_fatalSeparator}{Environment.NewLine}");
            }
        }
        catch { }
    }
}