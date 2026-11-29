# Revit OpenBIM CDE — Common Data Environment & AI-Assisted BIM Auditor

[![.NET 10 & .NET Framework 4.8](https://img.shields.io/badge/.NET-10.0%20%7C%204.8-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![Autodesk Revit 2024-2026](https://img.shields.io/badge/Autodesk%20Revit-2024%20%7C%202025%20%7C%202026-0696D7?logo=autodesk&logoColor=white)](https://www.autodesk.com/products/revit/overview)
[![buildingSMART BCF 2.1](https://img.shields.io/badge/buildingSMART-BCF%202.1%20Compliant-008080)](https://technical.buildingsmart.org/standards/bcf/)
[![ISO 19650 & ISO 9001:2015](https://img.shields.io/badge/Standards-ISO%2019650%20%7C%20ISO%209001-green)](https://www.iso.org/standard/68078.html)
[![Cloud 24/7](https://img.shields.io/badge/Deploy-Railway%2024%2F7-0B0D0E?logo=railway&logoColor=white)](https://revit-cde-production.up.railway.app)

**Revit OpenBIM CDE** es un Entorno Común de Datos (Common Data Environment) de código abierto diseñado para equipos de arquitectura e ingeniería. Proporciona visualización 3D web fluida sin costos por consumo de APIs propietarias (sin tarifas por modelo de Autodesk Forge / APS), control de versiones con bloqueo concurrente de modelos `.rvt`, gestión de incidencias estándar buildingSMART BCF 2.1 con sincronización de cámara nativa en Revit, y un puente de subsanación técnica asistido por Inteligencia Artificial (Antigravity + Revit MCP).

---

## 🌐 Enlaces del CDE en Vivo y Descarga

| Recurso | Enlace Directo | Descripción |
| :--- | :--- | :--- |
| **🚀 Instalador 1-Clic (.exe)** | [**Descargar RevitCDE-Setup.exe**](https://revit-cde-production.up.railway.app/api/installer/download) | Instalador autónomo para Autodesk Revit (detecta versión y configura Ribbon). |
| **🏢 Portal Cliente 3D (Proyecto Activo)** | [**Visor Web Marcona 220**](https://revit-cde-production.up.railway.app/p/marcona-220) | Visualizador interactivo 3D con Section Box, mediciones e incidencias con pines. |
| **📊 Consola de Federación CDE** | [**Panel de Federación CDE**](https://revit-cde-production.up.railway.app/federation.html) | Panel administrativo de modelos federados, versiones y bloqueos multi-puesto. |
| **📦 Paquete de Actualización (Bundle)** | [**Descargar RevitCDE_Bundle.zip**](https://revit-cde-production.up.railway.app/api/updates/bundle.zip) | DLLs compiladas para actualización manual o hot-reload. |

---

## 🎯 Vinculación con el Proyecto Activo y BIM Modeling Harness

Este repositorio está conectado activamente a los proyectos de coordinación del equipo y al estándar de calidad **BIM Modeling Harness** (`00_BIM_Harness` / ISO 19650 / ISO 9001:2015):

* **Proyecto en Curso:** **Edificio Residencial Marcona 220** (`01_Marcona220`).
* **Auditoría BIM Activa:** Detección y resolución de interferencias multidisciplinares entre Arquitectura y Estructura.
* **Incidencias en Seguimiento (BCF 2.1):**
  1. *Ajuste de Muro Puerta 4* — Nivel Azotea (+13.50) | Revit ID: `13712645`
  2. *Ajuste Muro de Puerta 3* — Nivel Azotea (+13.50) | Revit ID: `13712653`
  3. *Ajuste Muro de Puertas 2* — Nivel Azotea (+13.50) | Revit ID: `13738556`
  4. *Ajuste Muro de Puertas* — Nivel Piso 5 (+10.80) | Revit ID: `13712577`
  5. *Colisión Escalera con Muro* — Nivel Piso 5 (+10.80) | Revit ID: `13821457`
* **Criterios de Modelado:** Toda propuesta de modificación sigue los criterios de modelado estricto (uniones muro-losa, holguras de puertas, independización de losas y pasaje de escaleras) documentados en el Harness.

---

## 🏗 Arquitectura del Sistema

El ecosistema está construido bajo patrones de **Clean Architecture** y modularidad desacoplada:

```
┌────────────────────────────────────────────────────────────────────────┐
│                   AUTODESK REVIT (2024 / 2025 / 2026)                  │
│                                                                        │
│   [Ribbon Tab: "OpenBIM CDE"]                                          │
│   ├── 📂 Gestor CDE (Modeless Window - WPF)                            │
│   ├── 👁 Portal Cliente y BCF (Navegador 3D & Issues)                   │
│   └── ⚡ Actualizar Plugin (Hot-Reload Shadow Loader)                  │
│                                                                        │
│   [Servicios Internos]                                                 │
│   ├── OpenBimGeometryExtractor (Mallas PBR GLB con normales suaves)   │
│   ├── RevitBcfViewNavigator (Cálculo vectorial de cámaras BCF a RVT)   │
│   └── AntigravityBridgeService (Subsanación IA de 2 pasadas)           │
└─────────────────────────────────┬──────────────────────────────────────┘
                                  │ HTTPS (REST API / JSON / GLB)
                                  ▼
┌────────────────────────────────────────────────────────────────────────┐
│               REVIT CDE SERVER (ASP.NET Core .NET 10)                 │
│                                                                        │
│   ├── ProjectsController & ModelsController (Versionado CDE)           │
│   ├── ClientPortalController (Portal Cliente & Slugs /p/{slug})        │
│   ├── ClientAuthService (PBKDF2-SHA256 + HMAC-SHA256 Token)            │
│   ├── BcfImportService & BcfExportService (buildingSMART BCF 2.1)      │
│   └── UpdatesController (Distribución de instalador y DLL bundles)     │
└──────────────────┬─────────────────────────────────┬───────────────────┘
                   │                                 │
                   ▼                                 ▼
┌────────────────────────────────────┐  ┌────────────────────────────────┐
│   PORTAL WEB 3D (Three.js PBR)     │  │   AGENTE IA (Antigravity BIM)  │
│                                    │  │                                │
│  • Section Box con 6 manijas       │  │  • Pasada 1: Diagnóstico       │
│  • Gumball 3D para corte           │  │    inspeccionando con rvt-mcp  │
│  • Hatch PBR y contorno grueso CAD │  │  • Pasada 2: Subsanación       │
│  • Pines 3D con fotos y BCF        │  │    en Revit tras visto bueno   │
│  • ViewCube interactivo tipo Revit │  │  • Comentarios en CDE          │
└────────────────────────────────────┘  └────────────────────────────────┘
```

---

## ⚡ Características Principales

### 1. Visor 3D Web Minimalista y Cálido (Estilo ACC)
* **Slugs amigables:** Acceso directo mediante URL limpia por proyecto (ej. `/p/marcona-220`).
* **Section Box Inteligente:** Caja de corte volumétrica interactiva con 6 manijas ortogonales refinadas y gizmo de rotación/traslación.
* **Corte con Sello CAD:** Contorno grueso unificado con Stencil Buffer y sombreado sólido gris oscuro para destacar secciones constructivas.
* **Medición Multiformato:** Medición de distancias punto a punto con conversión instantánea a metros (`m`), centímetros (`cm`), milímetros (`mm`), pies (`ft`) y pulgadas (`in`), con capacidad de guardar la medición junto a la vista de cámara.
* **Navegación Intuitiva:** ViewCube interactivo tipo Revit con triángulos de giro cardinal a 90° y selector de perspectiva/axonométrica.
* **Aislamiento por Niveles:** Visualización de pisos sin obstrucción visual por losas o cielorrasos superiores.

### 2. Auditoría y Seguimiento de Incidencias BCF 2.1
* **Pines 3D Georreferenciados:** Colocación de pines en la superficie exacta de los elementos en el modelo 3D web con captura fotográfica automática.
* **Navegación 3D Instantánea en Revit:** Al hacer clic en cualquier incidencia dentro de Revit, el plugin calcula la matriz de proyección (cámara perspectiva u ortogonal) y configura una vista 3D nativa de Revit en el lugar exacto.
* **Interoperabilidad Total buildingSMART:** Importación y exportación de archivos `.bcf` y `.bcfzip` compatibles con Solibri, BIMcollab, Navisworks y Revit.

### 3. Subsanación Asistida por Inteligencia Artificial (Antigravity Bridge)
* **Protocolo de Seguridad en Dos Pasadas:**
  * **Pasada 1 (Diagnóstico):** El agente de IA lee la observación técnica, consulta la geometría y parámetros del elemento mediante `rvt-mcp` y genera un plan explicativo **sin modificar el modelo**.
  * **Pasada 2 (Ejecución):** Solo tras la aprobación explícita del usuario, la IA aplica las modificaciones geométricas necesarias en Revit y registra la trazabilidad en los comentarios de la incidencia en el CDE.

### 4. Seguridad, Roles y Protección de Propiedad Intelectual
* **Solo Visualización para Clientes:** El portal cliente solo transmite geometría binaria ligera (`.glb`). Las descargas del archivo nativo `.rvt` están estrictamente bloqueadas (código 403 Forbidden).
* **Autenticación Fuerte:** Contraseñas hasheadas con PBKDF2-SHA256 (100,000 rondas) y Salt aleatorio de 16 bytes.
* **Aislamiento de Datos:** Ningún dato sensible, contraseña o archivo de proyecto se aloja en el repositorio público de Git (gestionado vía `.gitignore` y almacenamiento de ejecución seguro).

---

## 📥 Guía de Instalación del Plugin de Revit

### Método 1: Instalador Automático (Recomendado)
1. Descarga el instalador: [**RevitCDE-Setup.exe**](https://revit-cde-production.up.railway.app/api/installer/download).
2. Ejecuta el archivo `.exe`.
3. El instalador detectará automáticamente tus versiones instaladas de Autodesk Revit (2024, 2025 o 2026), copiará el manifiesto `.addin` y descargará los ensamblados en `%APPDATA%\Autodesk\Revit\Addins\...`.
4. Abre Revit y encontrarás la pestaña **OpenBIM CDE** en la cinta superior.

### Método 2: Auto-Actualización en Caliente (Sin reiniciar Revit)
Si ya tienes el plugin instalado y se publica una nueva versión:
1. En Revit, ve a la pestaña **OpenBIM CDE**.
2. Haz clic en el botón **`⚡ Actualizar Plugin`**.
3. Gracias al sistema **Shadow Loader**, el plugin descargará las nuevas librerías y las recargará en memoria en caliente sin necesidad de cerrar ni reiniciar Autodesk Revit.

---

## 🛠 Compilación Local para Desarrolladores

Si deseas clonar y compilar el proyecto localmente:

### Requisitos
* SDK de [.NET 10.0](https://dotnet.microsoft.com/download) (para el Servidor CDE).
* [.NET Framework 4.8 Developer Pack](https://dotnet.microsoft.com/download/dotnet-framework/net48) (para el Add-in de Revit y el Instalador).
* Autodesk Revit 2024 o superior instalado.

### Pasos
```bash
# 1. Clonar el repositorio
git clone https://github.com/acasquinopaz2898/REVIT-CDE.git
cd REVIT-CDE

# 2. Restaurar dependencias
dotnet restore src/RevitCDE.Server/RevitCDE.Server.csproj

# 3. Compilar el Servidor
dotnet build src/RevitCDE.Server/RevitCDE.Server.csproj -c Release

# 4. Iniciar el servidor local
dotnet run --project src/RevitCDE.Server/RevitCDE.Server.csproj
# El servidor iniciará en http://localhost:5000
```

---

## 📑 Estructura Documental de Calidad (QMS / ISO 9001)

El desarrollo del proyecto está rigurosamente documentado bajo el estándar ISO 9001:2015 en la carpeta [`docs/QMS/`](docs/QMS/):

* **Matriz Maestra:** [`docs/QMS/DOC-INDEX.md`](docs/QMS/DOC-INDEX.md)
* **Procedimientos Operativos (SOP):**
  * `SOP-001`: Control Documental y Gestión de Cambios.
  * `SOP-002`: Ciclo de Vida y Versionado de Modelos Revit (CDE).
  * `SOP-003`: Registro de Modelos Nuevos y Depuración de Semillas.
* **Decisiones de Arquitectura (ADR):**
  * `ADR-001`: Arquitectura OpenBIM y Visualización Web Ligera.
  * `ADR-002`: Clean Architecture en Plugin y API.
  * `ADR-003`: Pipeline de Extracción de Mallas glTF/GLB.
  * `ADR-004`: Dynamic Shadow Loader & Hot-Reload para Add-ins.
  * `ADR-005`: Navegación Bidireccional BCF 2.1 y Recreación de Cámaras en Revit.
  * `ADR-006`: Protocolo de Subsanación Asistida por IA en 2 Pasadas con Antigravity.
* **Registros de Etapas (STAGE):**
  * `STAGE-01` a `STAGE-05`: Versionado, pipeline geométrico, retroceso de versiones, túneles seguros e instalador.
  * `STAGE-06`: Portal Cliente con branding dinámico, herramientas 3D avanzadas, BCF 2.1 e integración con IA.

---

## 📄 Licencia

Este proyecto se distribuye bajo los términos y directrices de código abierto OpenBIM para la digitalización y modernización de la industria de la construcción (AEC).
