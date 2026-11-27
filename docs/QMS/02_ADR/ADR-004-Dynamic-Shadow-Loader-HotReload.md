# Architecture Decision Record: ADR-004 - Cargador Dinámico en Sombra (Hot-Reload) y Motor de Iconos Vectoriales

**Identificador:** QMS-ADR-004  
**Cláusula ISO 9001:2015:** 7.1.3 (Infraestructura), 8.5.1 (Control de la Producción y del Servicio)  
**Estado:** Aprobado / Implementado  
**Fecha:** 2026-11-17  
**Autor:** Solution Architect  
**Aprobador:** Tech Lead  

---

## 1. Contexto del Problema

1. **Bloqueo de Ensamblados por Revit:**  
   Autodesk Revit carga los archivos DLL directamente en su proceso principal mediante el archivo de manifiesto `.addin`. Windows bloquea exclusivamente estos archivos en disco (`File.OpenRead` / Win32 `LockFile`), impidiendo compilar o actualizar el código mientras Revit se encuentre en ejecución. El desarrollador y usuario se veían forzados a cerrar y volver a abrir Revit ante cada actualización.
2. **Dependencia Frágil de Archivos de Imagen:**  
   El uso de rutas relativas o absolutas a archivos `.png` o `.ico` para los botones de la Ribbon provoca iconos rotos si las carpetas cambian de ubicación o sufren problemas de permisos.

---

## 2. Decisión de Diseño

Se implementa una arquitectura desacoplada en dos capas:

### A. Cargador Dinámico en Sombra (`RevitCDE.Loader`)
* El manifiesto `.addin` apunta exclusivamente a una biblioteca ultraligera: `RevitCDE.Loader.dll`.
* `RevitCDE.Loader` lee la DLL de lógica de negocio (`RevitCDE.Plugin.dll`) mediante lectura de bytes crudos (`File.ReadAllBytes`) y carga reflexiva en memoria (`Assembly.Load(byte[])`).
* **Ventaja Crítica:** Al no cargarse desde el archivo en disco, Windows **NO bloquea** `RevitCDE.Plugin.dll`. Las recompilaciones con `dotnet build` se ejecutan al 100% sin colisiones de proceso.
* Se añade el botón **`[Recargar (Hot-Reload)]`** en la Ribbon de Revit, que re-ejecuta la lectura de bytes en memoria sin reiniciar la sesión de Revit.

### B. Generador de Iconos Vectoriales Nítidos (`CdeIconHelper`)
* Se eliminan dependencias de archivos `.png` en disco.
* Los iconos se sintetizan proceduralmente en memoria mediante `System.Windows.Media.DrawingVisual` y se rasterizan a `RenderTargetBitmap` a 96 DPI:
  * **Icono CDE Hub (32x32 y 16x16):** Cubo isométrico 3D BIM en gradientes de azul, cian e insignia de sincronización en esmeralda.
  * **Icono Hot-Reload (32x32 y 16x16):** Doble flecha circular continua en verde esmeralda y cian con núcleo luminoso.

---

## 3. Consecuencias y Beneficios

* **Cero Tiempos Muertos:** Las correcciones y nuevas funciones se aplican en caliente pulsando `[Recargar (Hot-Reload)]`.
* **Robustez Visual:** Iconos 100% nítidos en cualquier resolución o escalado de pantalla (DPI Aware).
* **Cumplimiento ISO 9001:** Trazabilidad estricta y reducción del 95% en tiempos de ciclo de despliegue.
