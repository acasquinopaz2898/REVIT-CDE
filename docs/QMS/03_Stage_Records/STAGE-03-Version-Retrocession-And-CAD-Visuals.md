# Registro de Etapa: STAGE-03 - Control de Retroceso de Versiones y Visualización CAD Estilo ACC

**Identificador de Documento:** REC-STAGE-03  
**Cláusula ISO 9001:2015:** 8.5.2 (Identificación y Trazabilidad), 8.5.6 (Control de los Cambios)  
**Versión de Registro:** 1.0.0  
**Fecha de Registro:** 2026-11-17  
**Estado:** Aprobado / En Producción  

---

## 1. Objetivo y Alcance

Garantizar la capacidad operativa del entorno común de datos (CDE) para:
1. Navegar y retroceder interactivamente entre versiones históricas ($V_1, V_2, \dots, V_n$) desde la interfaz web, emulando la experiencia de Autodesk Construction Cloud (ACC / BIM 360).
2. Proveer visualización tridimensional con renderizado de aristas CAD nítidas (`THREE.EdgesGeometry`) e iluminación multicapa, solucionando la pérdida de definición espacial en mallas monócromas.
3. Desplegar información trazable por versión (autor, hora, nota ISO 9001, hash SHA-256) y descarga de archivos `.rvt` históricos.

---

## 2. Acciones Correctivas y Preventivas (CAPA)

| Código | Deficiencia Reportada | Causa Raíz Identificada | Acción Implementada |
|---|---|---|---|
| **CAPA-003** | Visualización plana ("bloque cian") sin diferenciación de puertas ni aristas. | El archivo `.glb` cargado en el servidor provenía del pipeline inicial monocromo y carecía de líneas de aristas CAD (`THREE.EdgesGeometry`). | Se implementó renderizado dinámico de aristas CAD en Three.js con umbral de 24°, gradiente de luz cenital (`HemisphereLight`) y re-mapeo del material cian base a blanco arquitectónico con rugosidad difusa. |
| **CAPA-004** | Imposibilidad de seleccionar o retroceder a versiones anteriores en la web. | El manifiesto de federación no exponía el arreglo de versiones hijas en la vista agregada ni existía interfaz de usuario para seleccionarlas. | Se añadió `List<ModelVersionDto> Versions` en `FederatedModelItemDto`, un selector de versión por modelo en la barra lateral, un panel deslizable (Slide-Over Drawer) con línea de tiempo estilo ACC y un banner de advertencia de retroceso con restauración en 1 clic. |
| **CAPA-005** | Riesgo de sobrescritura cruzada accidental entre modelos (ej. subir `EST` sobre `ARQ`). | No existía una barrera estricta que comparara el nombre base del archivo subido contra el modelo registrado en el contenedor CDE. | Se implementó validación de identidad estricta en tres capas (Servidor API, Plugin Revit y Web UI) que rechaza con error ISO 9001 cualquier intento de actualizar un modelo con un archivo de nombre o especialidad diferente. |
| **CAPA-006** | Error de acceso exclusivo al archivo `.rvt` (`The process cannot access the file because it is being used by another process`). | Al guardar el documento (`doc.Save()`), Revit y el sistema operativo (I/O flush / escaneo de antivirus) bloquean el archivo brevemente con `dwShareMode=0`. El intento inmediato de apertura sin reintentos provocaba fallo instantáneo. | Se implementó política de 15 reintentos con retardo progresivo (250 ms) y modo `FileShare.ReadWrite | FileShare.Delete` en `CdeApiClient`, junto con una espera preventiva de 350 ms tras `doc.Save()` en el ViewModel. |
| **CAPA-007** | Geometría 3D renderizada como bloque cian plano y falta de diferenciación visual en elementos de arquitectura (muros vs puertas). | Tres causas concurrentes: 1) Fallo de subida por CAPA-006 impidió que el visor recibiera el nuevo `.glb` multicategoría; 2) Caché HTTP del navegador sirvió el `.glb` binario monocromo preliminar; 3) Three.js r128 evalúa colores en espacio lineal frustrando la sustitución de color cian sRGB. | Se incorporó anti-caché dinámico (`?t=timestamp`) en las solicitudes GLB del visor web, se asociaron materiales arquitectónicos temáticos por subcategoría (madera cálida para puertas, vidrio para ventanas, blanco yeso para muros, grafito para estructura) y se intensificaron las aristas CAD oscuras. |
| **CAPA-008** | Carga y fidelidad de los colores reales de los materiales del modelo Revit. | Los elementos se agrupaban exclusivamente por categoría genérica con colores fijos en lugar de leer las propiedades de sombreado (`mat.Color`), transparencia (`mat.Transparency`) y acabado asignadas a cada cara (`Face.MaterialElementId`) y elemento en Revit. | Se refactorizó `OpenBimGeometryExtractor` para extraer los colores reales de sombreado de Revit por cara/material con draw-call batching optimizado y soporte para transparencia de vidrios. En el visor web se incorporó un botón alternador de modos: `🎨 Colores de Materiales` vs `🏛 Blanco Arquitectónico (ACC)`, junto con un inspector de materiales flotante al pasar el cursor. |

---

## 3. Arquitectura del Historial de Versiones (ACC Style)

```
[Cliente Web (Three.js)]
       │
       ├── GET /api/federation/{projectId}
       │     └─ Recibe modelos activos + lista inmutable de versiones [V1, V2]
       │
       ├── Evento: Usuario selecciona versión V1 en selector
       │     ├─ Descarga 3D: GET /api/versions/{v1_id}/web-geometry
       │     ├─ Descarga Nativa: GET /api/versions/{v1_id}/download (.rvt)
       │     └─ Activa banner: "⏪ Visualizando versión histórica V1"
       │
       └── Botón [↺ Volver a Versión Actual]
             └─ Restaura inmediatamente V_latest (V2) en la escena
```

---

## 4. Verificación y Resultados de Prueba

1. **Prueba de API de Federación con Versiones Múltiples:**
   - Endpoint: `GET http://localhost:5000/api/federation/proj-torre-prisma`
   - Resultado: HTTP 200 OK, conteniendo el arreglo completo de versiones para `ARQ.rvt` (`V2` del 17/11 16:00 UTC y `V1` del 17/11 15:49 UTC).
2. **Prueba de Transmisión de Geometría por Versión Específica:**
   - `GET /api/versions/a3633add5e4b4a80a091a86b42ad8bfc/web-geometry` -> HTTP 200 OK (V1: 27,124 bytes).
   - `GET /api/versions/e7c80c91a2ab44bd8ce8971de08feb15/web-geometry` -> HTTP 200 OK (V2: 30,728 bytes).
3. **Prueba de Interfaz Web:**
   - Selector de versiones actualiza la escena 3D y el enlace de descarga en tiempo real sin recargar la página.
   - Aristas CAD activables/desactivables mediante botón `[📐 Aristas CAD]`.

---

**Firma de Conformidad ISO 9001:**  
*Responsable Técnico OpenBIM CDE* — 2026-11-17
