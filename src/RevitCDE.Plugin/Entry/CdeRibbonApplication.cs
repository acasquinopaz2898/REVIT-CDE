using System;
using System.IO;
using System.Reflection;
using Autodesk.Revit.UI;
using RevitCDE.Plugin.Commands;
using RevitCDE.Plugin.UI;

namespace RevitCDE.Plugin.Entry
{
    public class CdeRibbonApplication : IExternalApplication
    {
        static CdeRibbonApplication()
        {
            AppDomain.CurrentDomain.AssemblyResolve += ResolvePluginAssembly;
        }

        public static Assembly? ResolvePluginAssembly(object sender, ResolveEventArgs args)
        {
            try
            {
                string requestedName = new AssemblyName(args.Name).Name;
                string pluginDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                if (string.IsNullOrEmpty(pluginDir)) return null;

                string target = Path.Combine(pluginDir, requestedName + ".dll");
                if (File.Exists(target))
                {
                    return Assembly.LoadFrom(target);
                }
            }
            catch { }
            return null;
        }

        public Result OnStartup(UIControlledApplication application)
        {
            try
            {
                string tabName = "Plugins";
                try
                {
                    application.CreateRibbonTab(tabName);
                }
                catch { }

                RibbonPanel panel = application.CreateRibbonPanel(tabName, "OpenBIM CDE");
                string thisAssemblyPath = Assembly.GetExecutingAssembly().Location;

                // Botón Principal: OpenBIM CDE Hub con Icono 3D Vectorial
                PushButtonData btnHubData = new PushButtonData(
                    "btnOpenBimCdeHub",
                    "OpenBIM\nCDE Hub",
                    thisAssemblyPath,
                    typeof(OpenCdeManagerCommand).FullName
                )
                {
                    ToolTip = "Abre el Entorno Común de Datos (CDE) para gestionar versiones de Revit, bloqueos concurrentes y federación 3D web.",
                    LargeImage = CdeIconHelper.CreateCdeHubIcon(32),
                    Image = CdeIconHelper.CreateCdeHubIcon(16)
                };

                // Botón de Recarga / Estado
                PushButtonData btnReloadData = new PushButtonData(
                    "btnOpenBimCdeReload",
                    "Recargar\n(Hot-Reload)",
                    thisAssemblyPath,
                    typeof(ReloadCdePluginCommand).FullName
                )
                {
                    ToolTip = "Verifica el estado del plugin y permite la recarga en caliente sin reiniciar Revit.",
                    LargeImage = CdeIconHelper.CreateReloadIcon(32),
                    Image = CdeIconHelper.CreateReloadIcon(16)
                };

                panel.AddItem(btnHubData);
                panel.AddItem(btnReloadData);

                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                TaskDialog.Show("Error CDE Ribbon", ex.Message);
                return Result.Failed;
            }
        }

        public Result OnShutdown(UIControlledApplication application)
        {
            return Result.Succeeded;
        }
    }
}
