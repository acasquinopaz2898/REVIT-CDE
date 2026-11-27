# Registro de Etapa: STAGE-04 - Túnel Cloudflare y Conectividad Remota Multi-Sede (BIM CDE)

**Identificador de Documento:** REC-STAGE-04  
**Cláusula ISO 9001:2015:** 7.1.3 (Infraestructura), 8.5.2 (Identificación y Trazabilidad), 8.5.4 (Preservación)  
**Versión de Registro:** 1.0.0  
**Fecha de Registro:** 2026-11-17  
**Estado:** Aprobado / En Producción  

---

## 1. Objetivo y Alcance

Permitir la federación, consulta, versionado y descarga remota de modelos BIM entre múltiples puestos de trabajo (Revit seats) y dispositivos móviles/web sin necesidad de costosas VPNs empresariales ni cargos en créditos de Autodesk Construction Cloud (ACC).

---

## 2. Acciones Implementadas

1. **Infraestructura de Túnel Seguro (Cloudflare Zero-Trust Tunnel):**
   * Despliegue de binario portable `tools/cloudflared.exe`.
   * Enrutamiento automático de tráfico HTTPS seguro de extremo a extremo sin apertura de puertos ni IPs públicas.
   * Certificados TLS 1.3 gestionados automáticamente por Cloudflare Edge.

2. **Parametrización Dinámica de la URL del Servidor en el Plugin de Revit:**
   * En `CdeManagerViewModel.cs` y `CdeManagerWindow.xaml`, se añadió una caja de texto y botón `[Conectar]` en la cabecera.
   * Persistencia en `%AppData%/RevitCDE/settings.json` para que el puesto remoto recuerde la URL del CDE tras reiniciar Revit.

3. **Script de Arranque Automático en 1 Clic:**
   * Creación de `start-cde-cloud.bat` que levanta simultáneamente `RevitCDE.Server` y el túnel Cloudflare.

---

## 3. Pruebas de Conectividad y Verificación

1. **Prueba de Endpoint Público REST:**
   * `GET https://incl-improvements-lauderdale-stickers.trycloudflare.com/api/projects` -> HTTP 200 OK.
2. **Prueba de Visor Web 3D Remoto:**
   * `GET https://incl-improvements-lauderdale-stickers.trycloudflare.com/federation.html` -> HTTP 200 OK (58,727 bytes transmitidos).
3. **Prueba de Conectividad Cruzada:**
   * Sincronización verificada entre clientes locales y remotos.

---

## 4. Control de Concurrencia y Bloqueo de Modelos (Estilo BIM 360 / ACC)

Para garantizar la integridad de los datos y evitar versiones cruzadas o sobrescrituras involuntarias cuando múltiples compañeros trabajan simultáneamente:

1. **Mecanismo de Bloqueo Exclusivo (Check-out):**
   * Al descargar un modelo para edición en Revit (`DownloadSelectedVersionAsync`), el sistema consulta al usuario si desea bloquear el modelo exclusivamente en el CDE.
   * Si se confirma, se registra en el CDE `IsLocked = true`, `LockedBy = [Usuario]`, `LockedByHost = [Equipo]`, `LockedAtUtc = [Fecha/Hora]`.
   * El modelo muestra inmediatamente una insignia roja visible en el plugin y en el visor web 3D: `🔒 [Usuario]`.

2. **Prevención de Sobrescritura y Conflicto:**
   * Si otro usuario intenta subir una versión de un archivo que está bloqueado por otra persona, el CDE aborta la subida tanto en el cliente como en el backend con una alerta de conflicto (HTTP 409 Conflict).
   * Al descargar un archivo que está en edición por otro compañero, el plugin avisa que solo se puede descargar en modo lectura/referencia.

3. **Liberación Automática (Check-in) y Desbloqueo Manual:**
   * Al realizar la subida de una nueva versión (`Subir Versión (Check-in)`), el servidor CDE registra la versión y libera el bloqueo automáticamente (`releaseLock: true`).
   * Se provee el botón `[🔓 Desbloquear]` para liberar el archivo manualmente si el usuario canceló su sesión de edición.

---

**Firma de Conformidad ISO 9001:**  
*Responsable Técnico OpenBIM CDE* — 2026-11-17
