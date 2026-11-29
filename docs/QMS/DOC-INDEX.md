# Matriz Maestra de Información Documentada (ISO 9001:2015 - Cláusula 7.5)

**Proyecto:** Revit OpenBIM CDE (Common Data Environment / Entorno Común de Datos)  
**Organización:** BIM & Software Quality Management  
**Fecha de Emisión Inicial:** 2026-11-17  
**Estado General:** VIGENTE / EN CONTROL  

---

## 1. Objeto y Alcance

Este registro maestro establece el control, identificación, revisión, aprobación y trazabilidad de toda la información documentada del sistema **Revit OpenBIM CDE**, conforme a los requerimientos de la norma **ISO 9001:2015** (Cláusula 7.5 - *Información Documentada*, Cláusula 8.5.2 - *Identificación y Trazabilidad* y Cláusula 8.5.6 - *Control de los Cambios*).

---

## 2. Registro Maestro de Documentos

| Código Documental | Título del Documento | Categoría | Rev. | Fecha Efectiva | Autor | Aprobador | Estado |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **QMS-DOC-IDX** | Matriz Maestra de Información Documentada | Registro Maestro | 2.1.0 | 2026-11-17 | BIM Dev Team | Lead Architect | **VIGENTE** |
| **QMS-SOP-001** | Procedimiento de Control Documental y Gestión de Cambios | SOP (Procedimiento) | 1.0.0 | 2026-11-17 | BIM Dev Team | QA Manager | **VIGENTE** |
| **QMS-SOP-002** | Ciclo de Vida y Versionado de Modelos Revit (CDE) | SOP (Procedimiento) | 1.0.0 | 2026-11-17 | BIM Dev Team | BIM Manager | **VIGENTE** |
| **QMS-SOP-003** | Registro de Modelos Nuevos y Depuración de Datos Semilla | SOP (Procedimiento) | 1.0.0 | 2026-11-17 | BIM Dev Team | QA Manager | **VIGENTE** |
| **QMS-ADR-001** | Arquitectura Técnica OpenBIM y Visualización Web Ligera | ADR (Decisión Técnica) | 1.0.0 | 2026-11-17 | Solution Architect | Lead Architect | **VIGENTE** |
| **QMS-ADR-002** | Patrones de Diseño y Clean Architecture en Plugin y API | ADR (Decisión Técnica) | 1.0.0 | 2026-11-17 | Solution Architect | Tech Lead | **VIGENTE** |
| **QMS-ADR-003** | Pipeline de Extracción de Mallas glTF/GLB y Carga Web Directa | ADR (Decisión Técnica) | 1.0.0 | 2026-11-17 | Solution Architect | Tech Lead | **VIGENTE** |
| **QMS-ADR-004** | Dynamic Shadow Loader & Hot-Reload para Add-ins de Revit | ADR (Decisión Técnica) | 1.0.0 | 2026-11-17 | Solution Architect | Tech Lead | **VIGENTE** |
| **QMS-ADR-005** | Navegación Bidireccional BCF 2.1 y Recreación Vectorial de Cámaras en Revit | ADR (Decisión Técnica) | 1.0.0 | 2026-11-29 | Solution Architect | Tech Lead | **VIGENTE** |
| **QMS-ADR-006** | Protocolo de Subsanación Asistida por IA en Dos Pasadas con Antigravity | ADR (Decisión Técnica) | 1.0.0 | 2026-11-29 | Solution Architect | Tech Lead | **VIGENTE** |
| **QMS-STG-001** | Registro de Etapa 1: Core de Versionado y Sincronización | Registro de Etapa | 1.0.0 | 2026-11-17 | BIM Dev Team | Project Director | **COMPLETADO** |
| **QMS-STG-002** | Registro de Etapa 2: Motor de Extracción Geométrica y Visor Web Real | Registro de Etapa | 1.1.0 | 2026-11-17 | BIM Dev Team | Project Director | **COMPLETADO** |
| **QMS-STG-003** | Registro de Etapa 3: Control de Retroceso de Versiones y Visualización CAD Estilo ACC | Registro de Etapa | 1.2.0 | 2026-11-17 | BIM Dev Team | Project Director | **COMPLETADO** |
| **QMS-STG-004** | Registro de Etapa 4: Túnel Cloudflare y Conectividad Remota Multi-Sede (BIM CDE) | Registro de Etapa | 1.0.0 | 2026-11-17 | BIM Dev Team | Project Director | **COMPLETADO** |
| **QMS-STG-005** | Registro de Etapa 5: Instalador Web (.exe) y Auto-Actualizador en Caliente (Hot-Reload) | Registro de Etapa | 1.0.0 | 2026-11-17 | BIM Dev Team | Project Director | **COMPLETADO** |
| **QMS-STG-006** | Registro de Etapa 6: Portal Cliente 3D, Auditoría BCF 2.1 y Subsanación Asistida por IA | Registro de Etapa | 1.0.0 | 2026-11-29 | BIM Dev Team | Project Director | **COMPLETADO** |

---

## 3. Convención de Códigos y Taxonomía

* **`QMS-SOP-###`**: *Standard Operating Procedures* (Procedimientos Operativos Estandarizados).
* **`QMS-ADR-###`**: *Architecture Decision Records* (Decisiones de Diseño y Arquitectura de Software).
* **`QMS-STG-###`**: *Stage & Delivery Records* (Registros de Entrega, Pruebas y Trazabilidad por Etapa).
* **`QMS-VAL-###`**: *Verification & Validation Reports* (Actas de Pruebas de Calidad y Rendimiento).

---

## 4. Control de Revisiones de la Matriz

| Rev. | Fecha | Descripción del Cambio | Responsable |
| :--- | :--- | :--- | :--- |
| **1.0.0** | 2026-11-17 | Creación inicial de la estructura documental del proyecto bajo estándar ISO 9001:2015. | BIM Dev Team |
| **1.1.0** | 2026-11-17 | Incorporación de Fase 2: ADR-003 y STAGE-02 (Pipeline Geométrico y Visor Web Real). | BIM Dev Team |
| **1.2.0** | 2026-11-17 | Incorporación de SOP-003: Procedimiento de Registro de Modelos Nuevos, Depuración de Semillas y Gestión Multidisciplinar. | BIM Dev Team |
| **1.3.0** | 2026-11-17 | Incorporación de CAPA-001 y CAPA-002: Transmisión MIME binaria GLB y endpoints de eliminación procedural de modelos. | BIM Dev Team |
| **1.4.0** | 2026-11-17 | Incorporación de STAGE-03 (CAPA-003 y CAPA-004): Retroceso de versiones estilo ACC, Slide-Over drawer y contornos CAD con sombreado PBR. | BIM Dev Team |
| **1.5.0** | 2026-11-17 | Incorporación de ADR-004 y CAPA-005: Arquitectura Shadow Loader (Hot-Reload) para Revit 2024, iconos vectoriales y barrera contra sobrescritura cruzada. | BIM Dev Team |
| **1.6.0** | 2026-11-17 | Incorporación de CAPA-006 y CAPA-007: Tolerancia a bloqueo de archivo en guardado (.rvt), anti-caché web GLB y diferenciación cromática de puertas vs muros. | BIM Dev Team |
| **1.7.0** | 2026-11-17 | Incorporación de CAPA-008: Extracción nativa de colores de sombreado de materiales Revit (`mat.Color`), transparencia y selector dinámico de modos de visualización. | BIM Dev Team |
| **1.8.0** | 2026-11-17 | Incorporación de STAGE-04: Túnel Cloudflare (Zero-Trust) para pruebas remotas multi-computadora ($0 USD), selector de servidor CDE en plugin Revit y script de arranque `start-cde-cloud.bat`. | BIM Dev Team |
| **1.9.0** | 2026-11-17 | Incorporación de Control de Concurrencia Multi-Puesto estilo BIM 360: Check-out exclusivo al descargar, insignias de bloqueo en tiempo real (Revit + Web 3D), barrera preventiva contra sobrescritura cruzada y liberación automática en Check-in. | BIM Dev Team |
| **2.0.0** | 2026-11-17 | Incorporación de STAGE-05: Instalador ejecutable autónomo `RevitCDE-Setup.exe` publicado en la web (descarga en 1 clic), empaquetado dinámico de bundle ZIP y botón de Auto-Actualización en caliente `[⚡ Actualizar Plugin]` para sincronización de código sin reiniciar Revit. | BIM Dev Team |
| **2.1.0** | 2026-11-17 | Incorporación de Ventana No Modal (`Modeless` con `RevitExternalEventDispatcher`) para interactividad completa de Revit al minimizar, y Flujo de Trabajo en la Nube estilo ACC / Desktop Connector (`[📂 Abrir en Revit (ACC)]`) con Workspace Cache local automatizado. | BIM Dev Team |
