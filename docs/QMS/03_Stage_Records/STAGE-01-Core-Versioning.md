# Registro de Etapa 1: Core de Versionado y Sincronización en la Nube

---
**Código de Registro:** QMS-STG-001  
**Etapa:** FASE 1 - CORE DE VERSIONADO Y SINCRONIZACIÓN BÁSICA  
**Proyecto:** Revit OpenBIM CDE  
**Norma de Referencia:** ISO 9001:2015 (8.5.1, 8.5.2, 9.1.3)  
**Revisión:** 1.0.0  
**Fecha de Inicio:** 2026-11-17  
**Estado:** EN EJECUCIÓN  
**Responsable Técnico:** BIM Dev Team  
---

## 1. Objetivo de la Etapa 1

Desarrollar la infraestructura base del CDE que permita conectar Autodesk Revit 2024 con la plataforma de almacenamiento, gestionando proyectos, subida de archivos `.rvt`, generación secuencial e inmutable de versiones ($V_1, V_2, \dots$), control de bloqueo de modelos (Check-in / Check-out) y notas de entrega para auditoría.

---

## 2. Matriz de Requerimientos y Entregables (Trazabilidad)

| ID Req. | Descripción del Requerimiento | Componente Técnico | Criterio de Aceptación | Estado |
| :--- | :--- | :--- | :--- | :--- |
| **REQ-01.1** | Modelo de Datos Unificado para Proyectos y Versiones | `RevitCDE.Core` | Entidades inmutables `Project`, `ModelFile`, `ModelVersion` con validaciones de integridad. | **COMPLETADO** |
| **REQ-01.2** | API Backend de Gestión y Versionado | `RevitCDE.Server` | Endpoints REST para crear proyectos, consultar versiones, subir archivos y gestionar bloqueos. | **COMPLETADO** |
| **REQ-01.3** | Servicio de Almacenamiento Modular (Local/S3) | `RevitCDE.Server.Storage` | Almacenamiento de archivos con hashing SHA-256 e inmutabilidad física por directorio de versión. | **COMPLETADO** |
| **REQ-01.4** | Plugin Revit 2024: Explorador de CDE | `RevitCDE.Plugin.UI` | Ventana WPF MVVM para listar proyectos, ver historial de versiones ($V_1, V_2 \dots$) y estado de bloqueo. | **COMPLETADO** |
| **REQ-01.5** | Plugin Revit 2024: Subida de Versión (Check-in) | `RevitCDE.Plugin.Application` | Permite guardar el archivo activo, capturar nota de cambio y subirlo al CDE incrementando la versión. | **COMPLETADO** |
| **REQ-01.6** | Protocolo de Bloqueo Concurrente | `RevitCDE.Core / Server` | Bloqueo exclusivo al editar para evitar conflictos de sobreescritura entre múltiples usuarios. | **COMPLETADO** |

---

## 3. Registro de Cambios e Implementación de Código

| Fecha | Componente / Archivo | Tipo de Cambio | Descripción del Cambio | Autor |
| :--- | :--- | :--- | :--- | :--- |
| 2026-11-17 | `docs/QMS/*` | Documentación | Creación del sistema de gestión documental ISO 9001:2015, SOPs y ADRs. | BIM Dev Team |
| 2026-11-17 | `RevitCDE.Core` | Creación | Entidades del dominio, DTOs, interfaces de repositorio y servicios de almacenamiento. | BIM Dev Team |
| 2026-11-17 | `RevitCDE.Server` | Creación | Web API ASP.NET Core 8 con endpoints REST, Swagger y Storage Provider. | BIM Dev Team |
| 2026-11-17 | `RevitCDE.Plugin` | Creación | Interfaz WPF MVVM, cliente HTTP, comandos de Revit 2024 e integración en el Ribbon. | BIM Dev Team |
| 2026-11-17 | `CdeApiClient.cs` | Corrección (CAPA) | Eliminación de bloqueo en archivo .rvt activo mediante copia shadow no bloqueante (`FileShare.ReadWrite`). | BIM Dev Team |

---

## 4. Evidencia de Validación y Criterio de Pase

* **Prueba de Integridad de Hash:** Cada versión subida genera y valida un hash SHA-256 idéntico en cliente y servidor.
* **Prueba de Inmutabilidad:** Al solicitar $V_1$ después de haberse subido $V_2$, el binario retornado es exactamente el archivo original sin alteraciones.
* **Prueba de Bloqueo:** Si el Usuario A bloquea el archivo, el intento de subida por el Usuario B es rechazado con código HTTP 409 (*Conflict*) informando quién tiene el bloqueo.
