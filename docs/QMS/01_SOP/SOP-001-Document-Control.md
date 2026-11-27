# Procedimiento Operativo Estandarizado: Control Documental y Gestión de Cambios

---
**Código de Documento:** QMS-SOP-001  
**Título:** Procedimiento de Control Documental y Gestión de Cambios de Software  
**Norma de Referencia:** ISO 9001:2015 (Cláusulas 7.5, 8.5.2, 8.5.6)  
**Revisión:** 1.0.0  
**Fecha de Entrada en Vigor:** 2026-11-17  
**Estado:** VIGENTE / APROBADO  
**Autor:** BIM Dev Team  
**Aprobador:** QA & BIM Management  
---

## 1. Propósito

Definir las directrices obligatorias para la creación, revisión, aprobación, almacenamiento y actualización de toda la documentación técnica y funcional generada durante el desarrollo del sistema **Revit OpenBIM CDE**, garantizando la integridad, trazabilidad y reproducibilidad del software según la norma **ISO 9001:2015**.

## 2. Alcance

Aplica a todos los componentes del sistema:
1. Plugin de Revit 2024 (`RevitCDE.Plugin`).
2. Núcleo compartido y reglas de negocio (`RevitCDE.Core`).
3. Servidor de Gestión y Almacenamiento (`RevitCDE.Server`).
4. Visor Web OpenBIM (`RevitCDE.Web`).

## 3. Requerimientos de Información Documentada (ISO 9001:2015 - 7.5.2)

Cada documento creado o modificado en el proyecto debe contener obligatoriamente el siguiente encabezado de metadatos estandarizado:

```markdown
---
Código de Documento: QMS-[TIPO]-[NUM]
Título:              [Nombre descriptivo del documento]
Revisión:            [vX.Y.Z siguiendo Versionado Semántico]
Fecha:               [AAAA-MM-DD]
Estado:              [BORRADOR | EN REVISIÓN | APROBADO | HISTÓRICO]
Autor:               [Nombre o Rol]
Aprobador:           [Nombre o Rol]
Cláusula ISO 9001:   [Numeral aplicable]
---
```

## 4. Flujo Obligatorio al Añadir Nuevas Funcionalidades

Cada vez que se planifique e implemente una nueva característica técnica en el software, se debe ejecutar el siguiente ciclo de calidad:

```mermaid
flowchart TD
    A["1. Identificación de Necesidad"] --> B["2. Registro en ADR\n(Decisión de Diseño)"]
    B --> C["3. Implementación de Código\n(Con documentación inline)"]
    C --> D["4. Verificación y Pruebas Unitarias\n(Validation Testing)"]
    D --> E["5. Actualización en Registro de Etapa\n(QMS-STG-###)"]
    E --> F["6. Aprobación y Actualización de Matriz\n(QMS-DOC-IDX)"]
```

1. **Definición y Diseño (ADR):** Si la funcionalidad altera la estructura de datos, protocolos o APIs, se registra un *Architecture Decision Record* en `docs/QMS/02_ADR/`.
2. **Documentación en Código:** Las clases, métodos y entidades deben contar con comentarios de documentación XML (`/// <summary>`) detallando precondiciones, postcondiciones y tratamiento de excepciones.
3. **Registro en Registro de Etapa:** Se añade una entrada formal en el documento de etapa correspondiente (`STAGE-XX.md`) detallando:
   - Identificador de la función (Feature ID).
   - Componentes afectados (Archivos modificados/creados).
   - Evidencia de prueba exitosa (Test Evidence).
4. **Actualización de la Matriz Maestra:** Se asienta el cambio en `DOC-INDEX.md` incrementando la versión semántica.

## 5. Control de Registros Históricos e Inmutabilidad

Los documentos en estado **APROBADO** o **HISTÓRICO** no se sobrescriben de manera destructiva. Si un procedimiento cambia, se crea una nueva revisión (`1.1.0` o `2.0.0`) y se asienta el historial de cambios al pie del documento.
