# Procedimiento Operativo Estandarizado (SOP-003)
## Registro de Modelos Nuevos, Depuración de Datos Semilla y Gestión Multidisciplinar

**Código Documental:** QMS-SOP-003  
**Versión:** 1.0.0  
**Fecha de Emisión:** 2026-11-17  
**Norma de Referencia:** ISO 9001:2015 (Cláusula 7.5, Cláusula 8.5.2)  
**Estado:** VIGENTE / EN CONTROL  

---

### 1. Objeto
Definir las directrices para el registro auditable de nuevos archivos de modelo (`.rvt`), la depuración controlada de modelos demostrativos/semilla, y la creación de nuevos proyectos limpios en el Entorno Común de Datos (OpenBIM CDE) desde Autodesk Revit o la plataforma Web.

---

### 2. Flujo Operativo 1: Subida de Modelos desde Autodesk Revit 2024 (Plugin)

1. **Apertura de Proyecto Activo:**  
   El usuario abre su modelo de trabajo en Autodesk Revit (ej: `demo.rvt` o el modelo real del proyecto).
2. **Acceso al Hub CDE:**  
   En la cinta de opciones, pestaña **Plugins**, panel **OpenBIM CDE**, pulsar el botón **OpenBIM CDE Hub**.
3. **Registro del Contenedor de Modelo:**  
   * En la sección superior derecha *"MODELO ACTIVO EN AUTODESK REVIT"*, el plugin detecta el nombre del archivo activo.
   * Si el modelo aún no está en la lista del CDE, pulsar **`[+ Registrar en CDE]`**.
   * El sistema asigna automáticamente la disciplina BIM correspondiente y crea el contenedor en el proyecto activo.
4. **Registro de Versión (Check-in Auditable):**  
   * En la caja inferior *"REGISTRO DE NUEVA VERSIÓN (CHECK-IN AUDITABLE)"*, ingresar la **Nota de Cambio** descriptiva (ejemplo: *"V1: Levantamiento inicial de muros y ejes"*).
   * Pulsar **`[Subir Versión (Check-in)]`**.
   * El plugin:
     1. Guarda y copia el `.rvt` nativo.
     2. Extrae y triangula los sólidos visibles a un archivo ligero `.glb` OpenBIM.
     3. Calcula la firma criptográfica **SHA-256** para trazabilidad e inmutabilidad.
     4. Transmite ambos archivos por HTTP multipart a `http://localhost:5000`.

---

### 3. Flujo Operativo 2: Subida y Creación de Proyectos desde la Web

1. Ingresar a **`http://localhost:5000/federation.html`**.
2. **Crear un Proyecto Limpio:**  
   * En la barra superior, junto a *"PROYECTO:"*, hacer clic en **`[+ Nuevo Proyecto]`**.
   * Ingresar el nombre (ejemplo: *"Complejo Residencial Las Palmeras"*) y código.
   * El CDE creará un entorno completamente vacío con 0 archivos de ejemplo.
3. **Subir Versión Web:**  
   * Pulsar el botón verde **`[↑ Subir Versión Web]`**.
   * Seleccionar *"⭐ [+] Registrar como Nuevo Modelo en el Proyecto"*.
   * Arrastrar o seleccionar el archivo `.rvt` o `.glb`.
   * Ingresar la **Nota de Cambio** y el **Autor**.
   * Pulsar **`[Confirmar y Subir Versión]`**.

---

### 4. Flujo Operativo 3: Depuración / Eliminación de Archivos de Ejemplo

1. **Eliminar Modelos Individuales:**
   * **Desde la Web:** En la barra lateral izquierda *"Disciplinas Federadas"*, cada tarjeta de modelo posee un botón rojo de papelera **`🗑`**. Al hacer clic y confirmar, el modelo y su historial se eliminan de inmediato.
   * **Desde Revit:** En la ventana *OpenBIM CDE Hub*, seleccionar el modelo de ejemplo de la lista y pulsar el botón **`🗑 Eliminar`**.
2. **Eliminar el Proyecto Completo de Ejemplo ("Torre Prisma"):**
   * En la plataforma Web, con el proyecto de prueba seleccionado, pulsar el botón rojo **`🗑 Eliminar Proyecto`** en la cabecera.

---

### 5. Control de Cambios

| Versión | Fecha | Descripción del Cambio | Elaborado Por |
| :--- | :--- | :--- | :--- |
| **1.0.0** | 2026-11-17 | Emisión inicial del procedimiento de registro y depuración controlada. | BIM Dev Team |
