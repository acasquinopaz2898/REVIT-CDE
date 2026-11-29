# ADR-005: Navegación Bidireccional BCF 2.1 y Recreación Vectorial de Cámaras en Revit

**Código:** QMS-ADR-005  
**Estado:** APROBADO  
**Fecha:** 2026-11-29  
**Autor:** BIM & Solution Architecture Team  

---

## 1. Contexto

Los usuarios necesitan transferir incidencias de auditoría visual detectadas en la web (o en herramientas externas como Solibri y BIMcollab) hacia Autodesk Revit. Navegar manualmente hasta la habitación o elemento observado es lento y propenso a errores de perspectiva, especialmente en modelos con múltiples niveles y muros densos.

## 2. Decisión de Diseño

1. **Adopción del Estándar BCF 2.1 (buildingSMART):**
   * Estructura XML estándar: `markup.bcf`, `viewpoint.bcfv` y `snapshot.png` comprimidos en archivo ZIP con extensión `.bcf`.
   * Preservación de `CameraPerspective` (CameraViewPoint, CameraDirection, CameraUpVector, FieldOfView) y `CameraOrthogonal`.
   * Soporte de cajas de sección volumétricas (`ClippingPlanes`).

2. **Servicio `RevitBcfViewNavigator`:**
   * Utiliza la API nativa de Revit (`View3D.CreatePerspective` o `View3D.CreateIsometric`).
   * Convierte las coordenadas del sistema glTF (Y-Up, mano derecha) al sistema de coordenadas de Revit (Z-Up, pies imperiales):
     $$X_{revit} = X_{gltf} \cdot 3.28084$$
     $$Y_{revit} = -Z_{gltf} \cdot 3.28084$$
     $$Z_{revit} = Y_{gltf} \cdot 3.28084$$
   * Activa automáticamente la caja de corte (`BoundingBoxXYZ`) coincidente con la sección web y orienta la vista activa con `UIDocument.ActiveView`.

## 3. Consecuencias

* **Positivas:** Reducción drástica del tiempo de localización de incidencias en Revit (de minutos a 1 clic). Compatibilidad total con herramientas OpenBIM de la industria.
* **Consideraciones:** Revit requiere que la cámara de perspectiva tenga vectores de orientación ortogonales normalizados. El cálculo vectorial en C# asegura el ortogonalismo de `Up` y `Forward` antes de invocar `SetOrientation`.
