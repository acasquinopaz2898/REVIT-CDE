# Architecture Decision Record: Pipeline de Extracción Geométrica y Visualización Web Real

---
**Código de Documento:** QMS-ADR-003  
**Título:** Pipeline de Extracción de Mallas glTF/GLB y Carga Web Directa  
**Norma de Referencia:** ISO 9001:2015 (8.5.2 Trazabilidad) & OpenBIM Standards  
**Estado:** APROBADO  
**Fecha:** 2026-11-17  
**Autor:** Solution Architect  
**Aprobador:** Tech Lead & BIM Director  
---

## 1. Contexto

En la Fase 1 se logró el ciclo de vida de versiones de archivos `.rvt` nativos, pero un navegador web no puede renderizar directamente el formato binario propietario de Revit sin procesar sus sólidos. Se requiere un pipeline eficiente y de latencia cero para convertir la geometría 3D de Revit en un formato abierto de transmisión gráfica (**glTF 2.0 / GLB**) que cargue instantáneamente en el visor web.

## 2. Decisión Tomada

Se implementa una arquitectura híbrida cliente-servidor para la geometría:

1. **Extracción en Cliente (Plugin Revit 2024):**
   * El plugin implementa un extractor geométrico nativo (`OpenBimGeometryExtractor`) que recorre los sólidos de los elementos visibles (`Wall`, `Floor`, `FamilyInstance`, `Roof`, etc.) mediante la API de Revit (`GeometryElement` / `Solid` / `Mesh`).
   * Convierte las caras trianguladas en un archivo binario `.glb` (glTF binario) autocontenido con vértices, normales, colores de materiales e identificadores de elementos (Revit `UniqueId`).
   * Al hacer **Check-in**, el plugin transmite al servidor dos artefactos:
     1. El archivo maestro `.rvt`.
     2. El archivo gráfico `.glb` ligero (que suele pesar menos del 5% del `.rvt`).

2. **Carga Dual (Revit + Web Directa):**
   * Se habilita también un módulo de subida directa en la interfaz Web para usuarios que no tengan Revit abierto y deseen cargar un archivo `.rvt` o `.ifc`/`.glb`.

3. **Renderizado en Visor Web (Three.js GLTFLoader):**
   * El visor web descarga el `.glb` de la versión seleccionada por streaming HTTP y lo añade a la escena en menos de un segundo, permitiendo federar múltiples disciplinas y alternar versiones en tiempo real.

## 3. Consecuencias y Beneficios

* **Independencia de licencias cloud:** No se depende de ningún servidor de conversión externo ni de APIs de pago.
* **Velocidad:** El procesamiento se realiza aprovechando la GPU y CPU local del modelador durante el guardado de la versión.
* **Fidelidad:** Se preservan los colores de materiales y las coordenadas compartidas exactas del proyecto para una federación perfecta.
