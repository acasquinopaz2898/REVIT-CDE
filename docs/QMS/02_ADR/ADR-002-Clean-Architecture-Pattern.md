# Architecture Decision Record: Patrones de Diseño y Clean Architecture

---
**Código de Documento:** QMS-ADR-002  
**Título:** Implementación de Clean Architecture y Patrones de Diseño en Plugin y Backend  
**Estado:** APROBADO  
**Fecha:** 2026-11-17  
**Autor:** Solution Architect  
**Aprobador:** Tech Lead  
---

## 1. Contexto

Un sistema CDE requiere alta confiabilidad: manejar transferencias de archivos pesados, lidiar con la API nativa de Revit 2024 (que tiene restricciones de hilo único *UI Thread*), manejar transacciones de bases de datos y responder en tiempo real a clientes web y de escritorio. El código debe ser altamente desacoplado, testeable y mantenible a largo plazo.

## 2. Decisión Arquitectónica: Clean Architecture (Onion)

Tanto el cliente Revit como el servidor Backend se estructuran en capas concéntricas con regla de dependencia hacia adentro:

```
┌──────────────────────────────────────────────┐
│  Presentation / UI (WPF MVVM / Web API)      │
│  ┌────────────────────────────────────────┐  │
│  │  Infrastructure (S3, HTTP, DB, Revit)  │  │
│  │  ┌──────────────────────────────────┐  │  │
│  │  │  Application (Casos de Uso)      │  │  │
│  │  │  ┌────────────────────────────┐  │  │  │
│  │  │  │  Core / Domain (Entidades) │  │  │  │
│  │  │  └────────────────────────────┘  │  │  │
│  │  └──────────────────────────────────┘  │  │
│  └────────────────────────────────────────┘  │
└──────────────────────────────────────────────┘
```

### 2.1. Capa de Dominio (`RevitCDE.Core`)
* **Entidades Puras:** `Project`, `ModelFile`, `ModelVersion`, `LockRecord`, `UserSession`.
* **Value Objects:** `VersionNumber` (ej. V1, V2), `FileChecksum` (SHA-256), `BoundingBox3D`.
* **Interfaces del Dominio:** `IVersionRepository`, `IStorageService`, `ILockManager`.
* **Cero Dependencias externas:** No depende de RevitAPI ni de librerías de infraestructura.

### 2.2. Capa de Aplicación (`Application`)
* **Casos de Uso (Interactors):**
  - `UploadNewVersionUseCase`
  - `DownloadVersionUseCase`
  - `AcquireModelLockUseCase`
  - `ReleaseModelLockUseCase`
  - `GetFederationManifestUseCase`
* Orquesta los flujos de negocio sin conocer detalles técnicos de la base de datos o de Revit.

### 2.3. Capa de Infraestructura (`Infrastructure`)
* Implementa las interfaces de la capa de aplicación:
  - `S3StorageService`: Gestión de archivos binarios en MinIO / Cloudflare R2 / Disco.
  - `PostgreVersionRepository`: Persistencia de metadatos relacionales.
  - `RevitDocumentService`: Interacción segura con el `Document` y `Transaction` de Revit 2024.
  - `OpenBimGeometryExtractor`: Extractor de mallas optimizadas para el visor web.

### 2.4. Capa de Presentación (`UI / Presentation`)
* **Plugin de Revit:** Patrón **MVVM (Model-View-ViewModel)** usando XAML/WPF. Los ViewModels se enlazan mediante *Data Binding* y comandos (`ICommand`), garantizando que la lógica de presentación esté libre de llamadas directas a la API de Revit.
* **Backend:** Controladores RESTful (`VersionController`, `ProjectController`, `LockController`) y Hubs de SignalR para eventos en vivo.

## 3. Patrones de Diseño Específicos

| Patrón | Propósito en el CDE |
| :--- | :--- |
| **Repository** | Abstrae la persistencia de proyectos y versiones. Permite cambiar el motor de base de datos sin alterar los casos de uso. |
| **Unit of Work** | Garantiza atomicidad: si la subida del archivo o el registro de metadatos falla, no queda una versión corrupta. |
| **Observer (SignalR)** | Notifica instantáneamente a todos los usuarios de Revit y de la Web cuando se sube una nueva versión o se bloquea un archivo. |
| **Factory** | Construye los paquetes de exportación de geometría según la disciplina (ARQ, STR, MEP). |
| **Strategy** | Permite alternar entre diferentes proveedores de almacenamiento (Local, MinIO, S3) sin modificar la lógica del sistema. |
