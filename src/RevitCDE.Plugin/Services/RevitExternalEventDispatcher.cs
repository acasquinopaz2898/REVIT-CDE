using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Autodesk.Revit.UI;

namespace RevitCDE.Plugin.Services
{
    /// <summary>
    /// Despachador de eventos externos para ejecutar operaciones en el contexto API de Revit
    /// desde una ventana no modal (modeless) sin bloquear la interfaz de usuario de Revit.
    /// Incorpora bombeo forzado de mensajes Win32 para despertar el ciclo de descanso de Revit inmediatamente
    /// y temporizador de salvaguarda (timeout) para evitar bloqueos indefinidos.
    /// </summary>
    public class RevitExternalEventDispatcher : IExternalEventHandler
    {
        private readonly ExternalEvent _externalEvent;
        private Action<UIApplication>? _pendingAction;
        private TaskCompletionSource<bool>? _tcs;
        private readonly IntPtr _revitMainWindowHandle;

        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
        private const uint WM_NULL = 0x0000;

        public RevitExternalEventDispatcher(IntPtr revitMainWindowHandle = default)
        {
            _revitMainWindowHandle = revitMainWindowHandle;
            _externalEvent = ExternalEvent.Create(this);
        }

        public async Task<bool> RunAsync(Action<UIApplication> action, int timeoutMs = 15000)
        {
            if (_externalEvent == null)
            {
                throw new InvalidOperationException("El despachador de eventos de Revit no está inicializado.");
            }

            _pendingAction = action;
            _tcs = new TaskCompletionSource<bool>();
            
            // 1. Levantar el evento en Revit
            _externalEvent.Raise();

            // 2. Despertar el bucle de mensajes de Revit enviando WM_NULL si tenemos el handle
            if (_revitMainWindowHandle != IntPtr.Zero)
            {
                try
                {
                    PostMessage(_revitMainWindowHandle, WM_NULL, IntPtr.Zero, IntPtr.Zero);
                }
                catch { }
            }

            // 3. Salvaguarda: Esperar a que Revit ejecute la acción o abortar tras timeout sin congelar la UI
            var delayTask = Task.Delay(timeoutMs);
            var completedTask = await Task.WhenAny(_tcs.Task, delayTask);

            if (completedTask == _tcs.Task)
            {
                return await _tcs.Task;
            }
            else
            {
                System.Diagnostics.Debug.WriteLine($"[RevitCDE] Aviso: Evento externo tardó más de {timeoutMs}ms. Continuando con el flujo seguro.");
                _pendingAction = null;
                return false;
            }
        }

        public void Execute(UIApplication app)
        {
            try
            {
                _pendingAction?.Invoke(app);
                _tcs?.TrySetResult(true);
            }
            catch (Exception ex)
            {
                _tcs?.TrySetException(ex);
            }
            finally
            {
                _pendingAction = null;
            }
        }

        public string GetName() => "OpenBimCdeRevitDispatcher";
    }
}
