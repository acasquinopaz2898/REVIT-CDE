using System;
using System.IO;
using System.Reflection;
using System.Windows;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitCDE.Plugin.Services;
using RevitCDE.Plugin.UI.Views;

namespace RevitCDE.Plugin.Commands
{
    [Transaction(TransactionMode.Manual)]
    [Regeneration(RegenerationOption.Manual)]
    public class OpenCdeManagerCommand : IExternalCommand
    {
        private static CdeManagerWindow? _activeWindow = null;
        private static RevitExternalEventDispatcher? _dispatcher = null;

        static OpenCdeManagerCommand()
        {
            AppDomain.CurrentDomain.AssemblyResolve += (s, args) =>
            {
                try
                {
                    string req = new AssemblyName(args.Name).Name;
                    string dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                    if (dir == null) return null;
                    string target = Path.Combine(dir, req + ".dll");
                    if (File.Exists(target)) return Assembly.LoadFrom(target);
                }
                catch { }
                return null;
            };
        }

        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                // Si la ventana ya está abierta, simplemente restaurarla y traerla al frente sin bloquear Revit
                if (_activeWindow != null && _activeWindow.IsLoaded)
                {
                    if (_activeWindow.WindowState == WindowState.Minimized)
                    {
                        _activeWindow.WindowState = WindowState.Normal;
                    }
                    _activeWindow.Activate();
                    _ = _activeWindow.ViewModel?.RefreshActiveDocumentInfoAsync();
                    return Result.Succeeded;
                }

                // Cerrar cualquier instancia residual previa de otra recarga en caliente
                if (System.Windows.Application.Current != null)
                {
                    foreach (Window w in System.Windows.Application.Current.Windows)
                    {
                        if (w.GetType().Name == "CdeManagerWindow" && w != _activeWindow)
                        {
                            try { w.Close(); } catch { }
                        }
                    }
                }

                if (_dispatcher == null)
                {
                    _dispatcher = new RevitExternalEventDispatcher(commandData.Application.MainWindowHandle);
                }

                _activeWindow = new CdeManagerWindow(commandData.Application, _dispatcher);
                _activeWindow.Closed += (s, e) => _activeWindow = null;

                // Vincular Revit como dueño de la ventana (para minimizar ordenadamente y mantenerse sobre Revit si está enfocado)
                var helper = new System.Windows.Interop.WindowInteropHelper(_activeWindow);
                helper.Owner = commandData.Application.MainWindowHandle;

                // Mostrar de forma NO MODAL (Modeless / Show):
                // Permite usar Revit, rotar 3D, modelar y hacer otras cosas libremente mientras la ventana está abierta o minimizada.
                _activeWindow.Show();
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.ToString();
                TaskDialog.Show("OpenBIM CDE Error", ex.Message);
                return Result.Failed;
            }
        }
    }
}
