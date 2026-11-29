# ADR-006: Protocolo de Subsanación Asistida por IA en Dos Pasadas con Antigravity y BIM Modeling Harness

**Código:** QMS-ADR-006  
**Estado:** APROBADO  
**Fecha:** 2026-11-29  
**Autor:** BIM & Solution Architecture Team  

---

## 1. Contexto

La subsanación automatizada de incidencias en modelos BIM mediante Inteligencia Artificial (LLMs) conlleva un alto riesgo de corrupción geométrica si el modelo no valida la intención del usuario antes de aplicar modificaciones destructivas (ej. corte de muros, reubicación de escaleras o desfase de losas).

## 2. Decisión de Diseño: Protocolo Estricto de Dos Pasadas

Se establece como regla arquitectónica inquebrantable el **Protocolo de Dos Pasadas**:

```
[Incidencia BCF / CDE] ──► [PASADA 1: Diagnóstico] ──► [Explicación y Propuesta]
                                 │                            │
                                 ▼                            ▼
                       [Inspección rvt-mcp]           [Aprobación Humana]
                                                              │
                                                              ▼
                                                   [PASADA 2: Ejecución]
                                                              │
                                                              ▼
                                                   [Edición Revit & CDE Comment]
```

### Pasada 1 (Diagnóstico & Verificación de Criterio):
* El agente Antigravity recibe el ID de la incidencia y el ID de los elementos involucrados.
* Lee los criterios técnicos del **BIM Modeling Harness** (`00_BIM_Harness` / ISO 19650).
* Inspecciona parámetros, geometría y restricciones con herramientas de solo lectura de `rvt-mcp`.
* **Prohibición absoluta:** En la Pasada 1 está terminantemente prohibido modificar elementos en Revit.
* Salida: Diagnóstico claro explicando qué entendió, la causa raíz y el plan paso a paso.

### Pasada 2 (Ejecución Controlada):
* Requiere confirmación explícita del usuario (*"Proceder"* o visto bueno).
* Ejecuta las modificaciones en Revit con `rvt-mcp` (ajuste de cotas, desfases, recortes).
* Registra automáticamente un comentario de trazabilidad en la incidencia del CDE indicando los cambios efectuados.

## 3. Consecuencias

* **Seguridad Operativa:** Cero modificaciones accidentales en el modelo de producción.
* **Trazabilidad Total:** Registro documental de auditoría y aprendizaje en el changelog del Harness.
