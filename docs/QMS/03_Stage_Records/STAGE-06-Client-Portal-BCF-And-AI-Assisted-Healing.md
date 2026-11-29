# Registro de Etapa 6: Portal Cliente 3D, Auditoría BCF 2.1 y Subsanación Asistida por IA

**Código Documental:** QMS-STG-006  
**Proyecto:** Revit OpenBIM CDE  
**Revisión:** 1.0.0  
**Fecha:** 2026-11-29  
**Estado:** COMPLETADO / EN PRODUCCIÓN  
**Proyecto de Aplicación Activo:** Edificio Residencial Marcona 220 (`01_Marcona220`)

---

## 1. Alcance y Objetivos de la Etapa

Esta etapa consolida la transición de RevitCDE a un entorno de coordinación colaborativo completo de nivel empresarial:
1. **Portal de Presentación Cliente:** Modo solo visualización con enlaces amigables (`/p/{slug}`), paleta corporativa dinámica extraída del logotipo y bloqueo criptográfico de descargas `.rvt`.
2. **Herramientas de Visualización Avanzada:** Section Box con 6 manijas ortogonales, Gumball 3D para corte plano con hatch de stencil sólido, medición multiformato (`m`, `cm`, `mm`, `ft`, `in`) y ViewCube interactivo tipo Revit con triángulos cardinales de 90°.
3. **Auditoría e Interoperabilidad BCF 2.1:** Registro de incidencias con pines 3D, capturas fotográficas automáticas y compatibilidad bidireccional buildingSMART BCF 2.1 (`.bcf`).
4. **Navegación 3D en Revit:** Recreación instantánea de vistas 3D nativas en Autodesk Revit a partir de cualquier incidencia BCF mediante cálculo vectorial de cámara.
5. **Subsanación Asistida por IA (Antigravity Bridge):** Protocolo de 2 pasadas obligatorias (Pasada 1: Diagnóstico e inspección con `rvt-mcp` -> Pasada 2: Ejecución tras aprobación humana) vinculado al **BIM Modeling Harness**.

---

## 2. Entregables y Criterios de Aceptación

| ID | Entregable | Criterio de Aceptación | Estado |
| :--- | :--- | :--- | :--- |
| **ENT-06.1** | Portal Cliente `/p/marcona-220` | Acceso mediante URL amigable, branding cálido minimalista (#4B6A5E), login seguro y bloqueo 403 a descargas .rvt. | **APROBADO** |
| **ENT-06.2** | Herramientas 3D en Visor Web | Caja de corte ortogonal con 6 manijas, planos de corte con Gumball, hatch sólido gris oscuro y medición con guardado de vistas. | **APROBADO** |
| **ENT-06.3** | Motor BCF 2.1 | Importación y exportación de paquetes estándar BCF 2.1 buildingSMART con preservación de viewpoints, componentes y capturas. | **APROBADO** |
| **ENT-06.4** | Navegador 3D BCF en Revit | Al hacer clic en una incidencia en el plugin, Revit activa una vista 3D nativa con la cámara y caja de sección exacta. | **APROBADO** |
| **ENT-06.5** | Puente de Subsanación IA | Ejecución de auditoría en 2 fases con agente Antigravity respetando los criterios de modelado del BIM Modeling Harness. | **APROBADO** |
| **ENT-06.6** | Despliegue 24/7 en Nube | Despliegue continuo en Railway con contenedor Docker .NET 10 y descarga de instalador de un clic. | **APROBADO** |

---

## 3. Evidencia de Casos de Prueba en Proyecto Activo (Marcona 220)

Se importó y validó el paquete de incidencias `PRJ-001_Incidencias_20261129_1557.bcf` correspondiente al proyecto **Marcona 220**:
* **Incidencia 1:** Ajuste de Muro Puerta 4 (Azotea +13.50, Elemento `13712645`) — *Validada*.
* **Incidencia 2:** Ajuste Muro de Puerta 3 (Azotea +13.50, Elemento `13712653`) — *Validada*.
* **Incidencia 3:** Ajuste Muro de Puertas 2 (Azotea +13.50, Elemento `13738556`) — *Validada*.
* **Incidencia 4:** Ajuste Muro de Puertas (Piso 5 +10.80, Elemento `13712577`) — *Validada*.
* **Incidencia 5:** Colisión Escalera con Muro (Piso 5 +10.80, Elemento `13821457`) — *Validada*.

---

## 4. Trazabilidad de Cambios

* **Servidor:** Nuevos controladores `ClientPortalController`, servicios `ClientAuthService`, `BcfImportService`, `BcfExportService` y soporte para Dockerfile en Linux.
* **Plugin Revit:** Nuevos módulos `RevitBcfViewNavigator`, `AntigravityBridgeService`, pestaña de diálogo WPF `ClientPortalDialog` con pestañas de Usuarios, BCF y Navegación.
* **Seguridad:** Encriptación PBKDF2-SHA256 para credenciales y tokens HMAC-SHA256 asociados por proyecto.
