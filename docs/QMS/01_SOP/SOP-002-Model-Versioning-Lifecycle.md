# Procedimiento Operativo Estandarizado: Ciclo de Vida y Versionado de Modelos Revit en el CDE

---
**Código de Documento:** QMS-SOP-002  
**Título:** Procedimiento de Ciclo de Vida, Versionado y Bloqueo de Modelos BIM  
**Norma de Referencia:** ISO 9001:2015 (8.5.2 Trazabilidad) & ISO 19650-1 / 19650-2 (CDE Workflow)  
**Revisión:** 1.0.0  
**Fecha de Entrada en Vigor:** 2026-11-17  
**Estado:** VIGENTE / APROBADO  
**Autor:** BIM Dev Team  
**Aprobador:** BIM Director / QA Manager  
---

## 1. Propósito

Establecer las reglas estandarizadas para el almacenamiento, numeración secuencial, control de concurrencia (bloqueo/desbloqueo) y trazabilidad inmutable de los modelos de Autodesk Revit 2024 en el Entorno Común de Datos (**CDE**).

## 2. Definición del Esquema de Versionado

El CDE asigna a cada entrega de modelo una versión secuencial estricta y ascendente:
$$\text{Versión} = V_n \quad (V_1, V_2, V_3, \dots, V_k)$$

### Reglas de Inmutabilidad:
* Cada versión $V_n$ es **estrictamente inmutable** una vez confirmada en el servidor.
* **Nunca se sobrescribe** un archivo existente en el almacenamiento. Si un usuario sube modificaciones, se genera automáticamente $V_{n+1}$.
* El CDE almacena para cada versión:
  1. El archivo nativo `.rvt` completo.
  2. La representación ligera OpenBIM (geometría optimizada en `.frag` / `.gltf` para visualización web instantánea).
  3. Metadatos de auditoría: Usuario emisor, Timestamp UTC, Hash criptográfico SHA-256 (garantía de integridad), Notas de cambio (Commit Message), Disciplina (Arquitectura, Estructuras, MEP).

## 3. Estados del Modelo según ISO 19650

Cada versión puede transitar por los estados normativos del CDE:
1. **WIP (Work in Progress):** Archivo en edición local por un modelador.
2. **SHARED (Compartido / Federable):** Versión validada y subida al CDE disponible para federación con otras disciplinas y visualización en la web.
3. **PUBLISHED (Publicado):** Versión hito aprobada para construcción o entrega formal.
4. **ARCHIVED (Histórico):** Versiones obsoletas preservadas únicamente para trazabilidad y auditoría.

```mermaid
stateDiagram-v2
    [*] --> WIP : Creación local en Revit
    WIP --> SHARED : Subir al CDE (Incrementa V_n)
    SHARED --> WIP : Descargar / Checkout para edición
    SHARED --> PUBLISHED : Aprobación de Hito / Entrega
    SHARED --> ARCHIVED : Superado por V_n+1
    PUBLISHED --> ARCHIVED : Superado por nuevo Hito
```

## 4. Control de Concurrencia: Protocolo de Bloqueo (Check-out / Check-in)

Para evitar pérdidas de información o conflictos de trabajo en paralelo sobre un mismo archivo `.rvt`:

1. **Check-out (Bloquear para edición):**
   * Antes de iniciar una sesión de trabajo de fondo, el usuario solicita el bloqueo exclusivo del archivo desde el plugin de Revit o la web.
   * El CDE registra: `LockedBy: UserID`, `LockTimestamp: UTC`, `HostMachine: IP/Hostname`.
   * Otros usuarios pueden visualizar o descargar el archivo en modo "Solo Lectura", pero no pueden subir una nueva versión hasta que se libere el bloqueo.
2. **Check-in (Subir nueva versión y liberar):**
   * Al finalizar el trabajo, el usuario emite la acción **"Subir Nueva Versión"**.
   * Debe ingresar obligatoriamente una **Nota de Cambio** descriptiva (requisito de calidad ISO 9001).
   * El servidor genera $V_{n+1}$, genera la geometría web en segundo plano y desbloquea el archivo.
3. **Desbloqueo de Emergencia (Admin Override):**
   * En caso de bloqueo huérfano por desconexión o fuerza mayor, solo el rol Administrador del CDE puede forzar el desbloqueo tras confirmar con el usuario responsable.
