# Architecture Decision Record: Arquitectura Técnica OpenBIM y Visualización Web Ligera

---
**Código de Documento:** QMS-ADR-001  
**Título:** Elección de Pila Tecnológica OpenBIM para Visualización Web y Federación Ligera  
**Estado:** APROBADO  
**Fecha:** 2026-11-17  
**Autor:** Solution Architect  
**Aprobador:** Tech Lead & BIM Director  
---

## 1. Contexto y Problema

Los entornos tradicionales de Autodesk (como Autodesk Construction Cloud / BIM 360) requieren de la API propietaria de Autodesk Platform Services (APS / Forge) para renderizar modelos `.rvt` en la web. Esto introduce dos problemas críticos:
1. **Costos recurrentes por créditos cloud:** Cada traducción de modelo a SVF/SVF2 consume créditos de Autodesk y licencias por usuario.
2. **Dependencia y latencia:** Los archivos deben enviarse a servidores de Autodesk, aumentando los tiempos de procesamiento y limitando la personalización del motor de federación y control de versiones.

Se requiere una arquitectura independiente, de código abierto, con alto rendimiento de renderizado en el navegador y con costo de infraestructura mínimo y predecible.

## 2. Decisión Tomada

Se adopta una arquitectura basada en **OpenBIM y Geometría en Streaming** con los siguientes componentes:

### 2.1. Motor de Visualización Web 3D: ThatOpen Fragments / glTF + Three.js
* **Tecnología:** *@thatopen/components* (evolución de IFC.js) junto con buffers binarios optimizados (**Fragments `.frag`**) y compresión **glTF con Draco**.
* **Mecanismo:** En lugar de renderizar geometrías pesadas, el modelo se descompone en mallas instanciadas optimizadas con coordenadas compartidas.
* **Beneficios:**
  - Reducción del tamaño de transferencia de un 80% a 95% respecto al archivo `.rvt`.
  - Carga en memoria gráfica (VRAM) en menos de 1 segundo en el navegador.
  - Capacidad nativa de federación en el navegador: unir Arquitectura + Estructuras + MEP simplemente agregando sus fragmentos al mismo contexto WebGL.

### 2.2. Backend: ASP.NET Core 8 Web API
* **Razonamiento:** Revit 2024 y el ecosistema BIM empresarial operan en C#. Usar ASP.NET Core 8 en el backend permite:
  - Compartir contratos, DTOs y modelos de dominio matemáticos entre el Plugin de Revit y el Servidor.
  - Rendimiento superior en manejo de streaming de archivos grandes (soporte multipart y resumable).
  - WebSockets / SignalR integrados para sincronización en tiempo real entre Revit y la Web.

### 2.3. Almacenamiento de Objetos S3 / MinIO
* **Almacenamiento:** Compatible con la API estándar de Amazon S3. Permite almacenar tanto localmente (mediante MinIO o disco local) como en la nube (Cloudflare R2 con 0 costos de egreso o AWS S3).
* **Estructura de Directorios:**
  `/{ProjectId}/{ModelId}/v{VersionNumber}/{filename}.rvt`
  `/{ProjectId}/{ModelId}/v{VersionNumber}/web_geometry/{filename}.frag`

### 2.4. Base de Datos: PostgreSQL
* Maneja las relaciones entre Proyectos, Archivos, Versiones, Locks, Usuarios y Registro de Auditoría con soporte JSONB para parámetros BIM.

## 3. Consecuencias

* **Positivas:**
  - Cero costos por conversión de archivos de terceros.
  - Rendimiento óptimo en el visor web con control total sobre herramientas de corte, medición y metadatos.
  - Federación web directa y sin fricción.
* **Compromisos (Trade-offs):**
  - El plugin o un worker del CDE debe generar la representación ligera (Fragments / glTF) al momento de subir la versión. Esto se automatiza desde el pipeline del plugin al hacer *Check-in*.
