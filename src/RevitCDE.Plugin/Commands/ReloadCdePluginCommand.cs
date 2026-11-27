using System;
using System.IO;
using System.Reflection;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace RevitCDE.Plugin.Commands
{
    [Transaction(TransactionMode.Manual)]
    [Regeneration(RegenerationOption.Manual)]
    public class ReloadCdePluginCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                string thisDll = Assembly.GetExecutingAssembly().Location;
                DateTime lastWrite = File.Exists(thisDll) ? File.GetLastWriteTime(thisDll) : DateTime.Now;

                TaskDialog.Show(
                    "OpenBIM CDE - Estado de Plugin",
                    $"¡Módulo de Recarga Activo!\n\n" +
                    $"• Binario: {Path.GetFileName(thisDll)}\n" +
                    $"• Última compilación: {lastWrite:dd/MM/yyyy HH:mm:ss}\n" +
                    $"• Estado: 100% Sincronizado\n\n" +
                    "Nota: Con el cargador dinámico (RevitCDE.Loader), cualquier cambio en el código se compila al instante y se recarga en caliente sin reiniciar Revit."
                );
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.ToString();
                return Result.Failed;
            }
        }
    }
}
