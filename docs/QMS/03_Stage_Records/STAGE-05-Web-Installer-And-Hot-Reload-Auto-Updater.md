# Registro de Etapa: STAGE-05 - Instalador Web (.exe) y Auto-Actualizador en Caliente (Hot-Reload)

**Identificador de Documento:** REC-STAGE-05  
**Cláusula ISO 9001:2015:** 7.1.3 (Infraestructura), 8.5.1 (Control de la Producción y Provisión del Servicio), 8.5.6 (Control de los Cambios)  
**Versión de Registro:** 1.0.0  
**Fecha de Registro:** 2026-11-17  
**Estado:** Aprobado / En Producción  

---

## 1. Objeto y Alcance

Garantizar la distribución sencilla, desatendida y sin fricción técnica del plugin de Revit para nuevos puestos de trabajo (como compañeros de equipo remotos) a través de un instalador ejecutable (`.exe`) descargable directamente desde la web, junto con un mecanismo de auto-actualización (*Hot-Reload Auto-Update*) que sincroniza las últimas mejoras de código desarrolladas en el equipo principal hacia los equipos cliente sin necesidad de reinstalar ni reiniciar Autodesk Revit.

---

## 2. Componentes Técnicos Desarrollados

### 2.1. Instalador Autónomo de 1 Clic (`RevitCDE.Installer`)
* **Binario Resultante:** `RevitCDE-Setup.exe` (~20 KB).
* **Compatibilidad Nivel SO:** Compilado en `.NET Framework 4.8` nativo de Windows 10 y 11 (ejecución directa con doble clic sin necesidad de instalar runtimes adicionales de .NET).
* **Funcionalidad:**
  1. Detecta automáticamente la ruta de Add-ins de Autodesk Revit 2024 (`%APPDATA%\Autodesk\Revit\Addins\2024`).
  2. Descarga el paquete compilado más reciente desde el servidor CDE (`/api/updates/bundle.zip`).
  3. Descomprime los ensamblados en el directorio aislado `%APPDATA%\RevitCDE\bundle\`.
  4. Despliega el manifest `RevitCDE.addin` y `RevitCDE.Loader.dll`.
  5. Guarda la configuración del servidor en `%APPDATA%\RevitCDE\settings.json`.

### 2.2. Endpoints de Distribución y Actualización en el Servidor (`UpdatesController`)
* **`GET /api/updates/check`:** Provee metadatos de versión, fecha de compilación y notas de lanzamiento.
* **`GET /api/updates/bundle.zip`:** Empaqueta dinámicamente en memoria los binarios compilados más recientes (`RevitCDE.Plugin.dll`, `RevitCDE.Core.dll`, `RevitCDE.Loader.dll`).
* **`GET /api/installer/download`:** Entrega directamente el binario ejecutable `RevitCDE-Setup.exe` como descarga de navegador.

### 2.3. Distribución Web desde el Visor 3D (`federation.html`)
* Se integró en la barra superior un botón azul de acceso directo:
  `[📥 Descargar Plugin Revit (.exe)]` que invoca `/api/installer/download`.

### 2.4. Mecanismo de Actualización en Caliente en el Plugin (`CdeManagerViewModel`)
* Se incorporó en la ventana del gestor el botón:
  `[⚡ Actualizar Plugin]`.
* Al presionarlo, el plugin consulta al CDE si hay nuevas compilaciones, descarga el paquete `bundle.zip`, sobreescribe los archivos en disco (posible porque la arquitectura *Shadow Copy* de `RevitCDE.Loader` no bloquea los archivos de disco) y notifica al usuario para aplicar los cambios de inmediato con `[Recargar (Hot-Reload)]` sin cerrar Revit.

### 2.5. Ventana No Modal (Modeless) y Despachador de Eventos Externos (`RevitExternalEventDispatcher`)
* **Migración de `ShowDialog()` a `Show()`:** Se sustituyó la ventana modal bloqueante por una ventana no modal integrada al `MainWindowHandle` de Revit.
* **Beneficio Operativo:** El usuario puede minimizar la ventana del CDE, moverla a un segundo monitor y continuar modelando, rotando vistas 3D o ejecutando tareas en Revit libremente sin bloqueos de interfaz.
* **Despacho Seguro API (`IExternalEventHandler`):** Las acciones que interactúan con el documento activo (`doc.Save()`, extracción glTF y apertura de archivos) se despachan de forma asíncrona en el hilo principal de Revit mediante `ExternalEvent.Raise()`.

### 2.6. Espacio de Trabajo Transparente y Apertura Directa en Revit (Estilo ACC / BIM 360)
* **Apertura en 1 Clic (`[📂 Abrir en Revit (ACC)]`):** Elimina la necesidad de descargar manualmente el archivo con explorador de carpetas.
* **Caché Local Automatizada (`Workspace Cache`):** Ubicada en `%LOCALAPPDATA%\RevitCDE\Workspace\{ProjectName}\{ModelName}`. Compara hashes SHA-256 inmutables para evitar descargas redundantes si el archivo local ya está al día.
* **Check-out y Check-in Integrado:** Al presionar "Abrir en Revit", solicita el bloqueo exclusivo (`🔒`). El usuario edita libremente y, al presionar "Subir Versión (Check-in)", el sistema guarda, sincroniza al servidor CDE y libera el bloqueo automáticamente ("lo usa y de ahí lo deja").

---

## 3. Pruebas de Verificación y Validación (QA)

| ID Prueba | Procedimiento | Resultado Esperado | Resultado Obtenido | Estado |
| :--- | :--- | :--- | :--- | :--- |
| **TEST-UPD-01** | `GET /api/updates/check` | JSON con versión y fecha de compilación | HTTP 200 OK | **CONFORME** |
| **TEST-UPD-02** | `GET /api/updates/bundle.zip` | Archivo ZIP válido con las 3 DLLs | HTTP 200 OK (61.6 KB) | **CONFORME** |
| **TEST-UPD-03** | `GET /api/installer/download` | Binario ejecutable `RevitCDE-Setup.exe` | HTTP 200 OK (19.9 KB) | **CONFORME** |
| **TEST-UPD-04** | Acceso a través de Túnel Cloudflare | Descarga y verificación remota pública | HTTP 200 OK en Cloudflare Edge | **CONFORME** |

---

**Firma de Conformidad ISO 9001:**  
*Responsable Técnico OpenBIM CDE* — 2026-11-17
