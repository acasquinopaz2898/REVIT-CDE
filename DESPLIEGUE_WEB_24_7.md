# Despliegue Web 24/7 — OpenBIM CDE (CHECKIN PROYECTOS)

Esta guía sube tu servidor **OpenBIM CDE** a internet **24/7** en menos de 5 minutos para que:
* Puedas conectarte y subir cambios desde **Revit en tu casa** y **Revit en tu trabajo** con la misma URL.
* Tus **clientes** entren desde cualquier PC en internet con su enlace y contraseña, aunque tus computadoras estén apagadas.

---

## Opción Recomendada: Railway (muy simple y con volumen persistente)

1. Crea un repositorio **privado** en GitHub y sube la carpeta `RevitCDE`.
2. Entra a [railway.app](https://railway.app) → **New Project → Deploy from GitHub Repo** → selecciona tu repositorio.
   * Railway detectará automáticamente el `Dockerfile` y compilará el servidor.
3. **Agrega un Volumen Persistente (MUY IMPORTANTE para que no se borren tus modelos al reiniciar):**
   * Dentro del servicio → pestaña **Volumes → Add Volume** → Mount Path: **`/data`**.
4. **Variables de entorno** (pestaña **Variables**):
   * `CdeStorage__RootPath` = `/data/cde_storage`
5. **Generar tu URL pública HTTPS:**
   * Pestaña **Settings → Networking → Generate Domain** (ej. `https://checkin-cde.up.railway.app`).

---

## Alternativa 1-clic: Render (con `render.yaml`)

1. Sube la carpeta `RevitCDE` a un repositorio privado de GitHub.
2. En [render.com](https://render.com) → **New + → Blueprint** → selecciona tu repositorio.
3. Render leerá `render.yaml` y creará automáticamente el servidor Docker + disco persistente de 20 GB en `/data`.

---

## Cómo conectar Revit (Casa y Trabajo) + Clientes

1. **En Revit de tu trabajo:**
   * Abre `Plugins → OpenBIM CDE → OpenBIM CDE Hub`.
   * En **Servidor CDE:** pega tu URL web (ej. `https://checkin-cde.up.railway.app`) → clic en **`Conectar`**.
   * Sube tu proyecto/modelos normalmente con **`Subir Versión (Check-in)`**.
2. **En Revit de tu casa:**
   * Pega la **misma URL** en **Servidor CDE:** → **`Conectar`** → ya verás todos tus proyectos y podrás abrir/subir versiones desde casa.
   * Además, si actualizas el plugin, el botón **`⚡ Actualizar Plugin`** descarga las nuevas `.dll` desde tu propio servidor en la nube.
3. **Para tu cliente:**
   * En Revit haz clic en **`👁 Portal Cliente y BCF`** → configura nombre, contraseña y logo corporativo → pulsa **`📋 Copiar`**.
   * Envía ese enlace (`https://tu-url/client.html?projectId=...`) + contraseña por WhatsApp o correo. El cliente entra desde cualquier navegador sin instalar nada.
