using System;
using System.IO;
using System.Reflection;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitCDE.Plugin.UI;

namespace RevitCDE.Loader
{
    /// <summary>
    /// Cargador dinámico (Hot-Reload) para OpenBIM CDE.
    /// Carga la DLL de lógica de negocio (RevitCDE.Plugin.dll) leyendo sus bytes en memoria (File.ReadAllBytes),
    /// evitando bloqueos de archivo en disco y permitiendo recompilar y recargar sin reiniciar Revit.
    /// </summary>
    public class CdeHotReloadApplication : IExternalApplication
    {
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

                // Botón Principal: OpenBIM CDE Hub
                PushButtonData btnHub = new PushButtonData(
                    "btnOpenBimCdeHub",
                    "OpenBIM\nCDE Hub",
                    thisAssemblyPath,
                    typeof(HotReloadOpenCdeCommand).FullName
                )
                {
                    ToolTip = "Abre el Entorno Común de Datos (CDE) para gestionar versiones, bloqueos concurrentes y federación 3D web.",
                    LargeImage = CdeIconHelper.CreateCdeHubIcon(32),
                    Image = CdeIconHelper.CreateCdeHubIcon(16)
                };

                // Botón de Recarga: Hot-Reload sin reiniciar Revit
                PushButtonData btnReload = new PushButtonData(
                    "btnOpenBimCdeReload",
                    "Recargar\n(Hot-Reload)",
                    thisAssemblyPath,
                    typeof(HotReloadRefreshCommand).FullName
                )
                {
                    ToolTip = "Recarga la última compilación de RevitCDE.Plugin.dll en memoria sin necesidad de cerrar Revit.",
                    LargeImage = CdeIconHelper.CreateReloadIcon(32),
                    Image = CdeIconHelper.CreateReloadIcon(16)
                };

                panel.AddItem(btnHub);
                panel.AddItem(btnReload);

                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                TaskDialog.Show("Error CDE Loader", ex.Message);
                return Result.Failed;
            }
        }

        public Result OnShutdown(UIControlledApplication application)
        {
            return Result.Succeeded;
        }
    }

    /// <summary>
    /// Ejecutor dinámico de comandos mediante reflexión y lectura de bytes sin bloqueo de archivos.
    /// </summary>
    public static class DynamicAssemblyRunner
    {
        private static Assembly _loadedAssembly = null;

        public static string ResolveTargetDllPath()
        {
            // 1. Ubicación estándar en AppData del usuario (Instalador y Auto-Update)
#if NET8_0_OR_GREATER
            string appDataBundle = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "RevitCDE", "bundle", "2025", "RevitCDE.Plugin.dll");
#else
            string appDataBundle = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "RevitCDE", "bundle", "RevitCDE.Plugin.dll");
#endif
            if (File.Exists(appDataBundle)) return appDataBundle;

            // 2. Carpeta relativa al Loader (donde se ubica el .addin)
            string loaderDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            if (!string.IsNullOrEmpty(loaderDir))
            {
                string localPlugin = Path.Combine(loaderDir, "RevitCDE.Plugin.dll");
                if (File.Exists(localPlugin)) return localPlugin;

                string subPlugin = Path.Combine(loaderDir, "bundle", "RevitCDE.Plugin.dll");
                if (File.Exists(subPlugin)) return subPlugin;
            }

            // 3. Fallback de desarrollo en la máquina del autor
            string devPath = @"c:\Users\usuario\Desktop\SCRIPTS DE DYNAMO CHRSITIAN\RevitCDE\src\RevitCDE.Plugin\bin\Debug\RevitCDE.Plugin.dll";
            if (File.Exists(devPath)) return devPath;

            return appDataBundle;
        }

        static DynamicAssemblyRunner()
        {
            AppDomain.CurrentDomain.AssemblyResolve += (sender, args) =>
            {
                try
                {
                    string reqName = new AssemblyName(args.Name).Name;
                    string targetDll = ResolveTargetDllPath();
                    string dir = Path.GetDirectoryName(targetDll);
                    if (!string.IsNullOrEmpty(dir))
                    {
                        string target = Path.Combine(dir, reqName + ".dll");
                        if (File.Exists(target))
                        {
                            byte[] raw = File.ReadAllBytes(target);
                            return Assembly.Load(raw);
                        }
                    }

                    // Búsqueda adicional en directorio del Loader
                    string loaderDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                    if (!string.IsNullOrEmpty(loaderDir))
                    {
                        string target = Path.Combine(loaderDir, reqName + ".dll");
                        if (File.Exists(target))
                        {
                            byte[] raw = File.ReadAllBytes(target);
                            return Assembly.Load(raw);
                        }
                    }
                }
                catch { }
                return null;
            };
        }

        public static Result RunCommand(string fullClassName, ExternalCommandData commandData, ref string message, ElementSet elements, bool forceReload = false)
        {
            string targetDllPath = ResolveTargetDllPath();
            if (!File.Exists(targetDllPath))
            {
                TaskDialog.Show(
                    "OpenBIM CDE - DLL No Encontrada",
                    $"No se encontró el binario compilado en:\n{targetDllPath}\n\n" +
                    "Asegúrate de ejecutar el instalador o compilar el proyecto primero."
                );
                return Result.Failed;
            }

            try
            {
                if (forceReload || _loadedAssembly == null)
                {
                    // Cerrar ventanas CdeManagerWindow abiertas previamente para garantizar recarga limpia
                    try
                    {
                        if (System.Windows.Application.Current != null)
                        {
                            foreach (System.Windows.Window w in System.Windows.Application.Current.Windows)
                            {
                                if (w.GetType().Name == "CdeManagerWindow")
                                {
                                    try { w.Close(); } catch { }
                                }
                            }
                        }
                    }
                    catch { }

                    // Leer bytes crudos en memoria: NUNCA bloquea el archivo en disco
                    byte[] rawBytes = File.ReadAllBytes(targetDllPath);
                    _loadedAssembly = Assembly.Load(rawBytes);

                    if (forceReload)
                    {
                        DateTime lastWrite = File.GetLastWriteTime(targetDllPath);
                        // No salimos aquí: procedemos a ejecutar la clase para abrir la ventana actualizada automáticamente
                    }
                }

                Type cmdType = _loadedAssembly.GetType(fullClassName);
                if (cmdType == null)
                {
                    message = $"No se encontró la clase {fullClassName} dentro del ensamblado.";
                    return Result.Failed;
                }

                object instance = Activator.CreateInstance(cmdType);
                if (instance is IExternalCommand command)
                {
                    return command.Execute(commandData, ref message, elements);
                }

                message = $"La clase {fullClassName} no implementa IExternalCommand.";
                return Result.Failed;
            }
            catch (Exception ex)
            {
                message = ex.ToString();
                TaskDialog.Show("Error de Ejecución CDE", ex.Message);
                return Result.Failed;
            }
        }
    }

    [Transaction(TransactionMode.Manual)]
    [Regeneration(RegenerationOption.Manual)]
    public class HotReloadOpenCdeCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            return DynamicAssemblyRunner.RunCommand(
                "RevitCDE.Plugin.Commands.OpenCdeManagerCommand",
                commandData,
                ref message,
                elements,
                false
            );
        }
    }

    [Transaction(TransactionMode.Manual)]
    [Regeneration(RegenerationOption.Manual)]
    public class HotReloadRefreshCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            return DynamicAssemblyRunner.RunCommand(
                "RevitCDE.Plugin.Commands.OpenCdeManagerCommand",
                commandData,
                ref message,
                elements,
                true // Forzar recarga de bytes
            );
        }
    }
}
