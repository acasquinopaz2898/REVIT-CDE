import * as THREE from 'three';
import { BimClientViewerEngine } from './viewer-engine.js?v=20261202_v12';

// ================= STATE =================
const params = new URLSearchParams(window.location.search);
let projectId = params.get('projectId') || '';
const isInternalFederation = window.location.pathname.toLowerCase().includes('federation.html') || params.get('mode') === 'internal';
let clientToken = '';
let viewerName = 'Cliente';
let portalInfo = null;
let manifest = null;
let viewer = null;

let currentUnit = 'm';
let pendingMeasure = null;
let savedMeasurements = [];

let issues = [];
let editingIssueId = null;
let pendingPinData = null;

// Revit two-key shortcut buffer (ZE = Zoom Extents, ZS = Zoom Selection)
let lastKey = '';
let lastKeyTime = 0;

const UNIT_CONFIG = {
  m:  { factor: 1,       decimals: 2, suffix: 'm'  },
  cm: { factor: 100,     decimals: 1, suffix: 'cm' },
  mm: { factor: 1000,    decimals: 0, suffix: 'mm' },
  ft: { factor: 3.28084, decimals: 2, suffix: 'ft' },
  in: { factor: 39.3701, decimals: 1, suffix: 'in' }
};

function fmtDist(meters, unit = currentUnit) {
  const u = UNIT_CONFIG[unit] || UNIT_CONFIG.m;
  return `${(meters * u.factor).toFixed(u.decimals)} ${u.suffix}`;
}

function showToast(msg, durationMs = 2600) {
  const t = document.getElementById('toast');
  t.textContent = msg;
  t.classList.add('show');
  clearTimeout(showToast._timer);
  showToast._timer = setTimeout(() => t.classList.remove('show'), durationMs);
}

// ================= WARM MINIMALIST CORPORATE BRANDING ENGINE =================
function applyBrandingPalette(theme) {
  if (!theme) return;
  const root = document.documentElement.style;
  if (theme.primaryColor)   root.setProperty('--brand-primary', theme.primaryColor);
  if (theme.secondaryColor) root.setProperty('--brand-secondary', theme.secondaryColor);
  if (theme.accentColor)    root.setProperty('--brand-accent', theme.accentColor);
  if (theme.textOnPrimary)  root.setProperty('--text-on-primary', theme.textOnPrimary);

  // Keep warm minimalist studio lightness — subtly tint canvas stone surface toward brand hue
  if (theme.primaryColor) {
    root.setProperty('--surface-canvas', `color-mix(in srgb, ${theme.primaryColor} 4%, #EBEBE6)`);
    if (viewer) viewer.setBrandAccentColor(theme.primaryColor);
  }
}

function extractPaletteFromImageElement(img) {
  try {
    const c = document.createElement('canvas');
    const size = 64;
    c.width = size; c.height = size;
    const ctx = c.getContext('2d');
    ctx.drawImage(img, 0, 0, size, size);
    const data = ctx.getImageData(0, 0, size, size).data;

    const buckets = new Map();
    for (let i = 0; i < data.length; i += 4) {
      const a = data[i + 3];
      if (a < 140) continue;
      const r = data[i], g = data[i + 1], b = data[i + 2];
      const max = Math.max(r, g, b), min = Math.min(r, g, b);
      const sat = max === 0 ? 0 : (max - min) / max;
      const lum = (0.299 * r + 0.587 * g + 0.114 * b) / 255;
      if (lum > 0.90 || lum < 0.08 || sat < 0.14) continue;

      const key = `${Math.round(r / 24) * 24},${Math.round(g / 24) * 24},${Math.round(b / 24) * 24}`;
      buckets.set(key, (buckets.get(key) || 0) + (1 + sat * 2.5));
    }

    if (buckets.size === 0) return null;
    const sorted = Array.from(buckets.entries()).sort((a, b) => b[1] - a[1]);
    const [r1, g1, b1] = sorted[0][0].split(',').map(Number);

    let [r2, g2, b2] = [Math.min(255, r1 + 26), Math.min(255, g1 + 36), Math.min(255, b1 + 32)];
    for (let i = 1; i < sorted.length; i++) {
      const [cr, cg, cb] = sorted[i][0].split(',').map(Number);
      if (Math.hypot(cr - r1, cg - g1, cb - b1) > 70) { [r2, g2, b2] = [cr, cg, cb]; break; }
    }

    const toHex = (r, g, b) => '#' + [r, g, b].map((v) => Math.max(0, Math.min(255, Math.round(v))).toString(16).padStart(2, '0')).join('');
    const lumPrimary = (0.299 * r1 + 0.587 * g1 + 0.114 * b1) / 255;
    return {
      primaryColor: toHex(r1, g1, b1),
      secondaryColor: toHex(r2, g2, b2),
      accentColor: toHex(r1 * 0.78, g1 * 0.78, b1 * 0.78),
      textOnPrimary: lumPrimary > 0.65 ? '#181C1B' : '#FFFFFF',
      isCustomFromLogo: true
    };
  } catch {
    return null;
  }
}

function applyPortalBranding(info) {
  portalInfo = info;
  document.title = `${info.welcomeTitle || info.projectName} — Revisión BIM 3D`;

  document.getElementById('login-project-title').textContent = info.welcomeTitle || info.projectName;
  document.getElementById('login-project-subtitle').textContent = info.subtitle || 'Revisión Interactiva de Avance BIM 3D';
  document.getElementById('header-project-name').textContent = info.welcomeTitle || info.projectName;
  document.getElementById('header-project-sub').textContent = info.subtitle || info.projectCode || 'Revisión Interactiva de Avance BIM 3D';

  // Only apply custom theme if extracted from corporate logo; otherwise keep our refined sage-stone studio palette
  if (info.theme && info.theme.isCustomFromLogo) {
    applyBrandingPalette(info.theme);
  }

  const loginImg = document.getElementById('login-logo-img');
  const loginBadge = document.getElementById('login-default-badge');
  const headerImg = document.getElementById('header-logo-img');
  const headerBadge = document.getElementById('header-brand-fallback');

  if (info.hasLogo && info.logoUrl && !isInternalFederation) {
    loginImg.crossOrigin = 'anonymous';
    loginImg.onload = () => {
      loginImg.style.display = 'block';
      loginBadge.style.display = 'none';
      headerImg.src = info.logoUrl;
      headerImg.style.display = 'block';
      headerBadge.style.display = 'none';
      if (!info.theme || !info.theme.isCustomFromLogo) {
        const autoPal = extractPaletteFromImageElement(loginImg);
        if (autoPal) applyBrandingPalette(autoPal);
      }
    };
    loginImg.src = info.logoUrl;
  } else {
    loginImg.style.display = 'none';
    loginBadge.style.display = 'flex';
    headerImg.style.display = 'none';
    headerBadge.style.display = 'flex';
  }

  document.getElementById('password-field-group').style.display = info.requiresPassword ? 'flex' : 'none';
  document.getElementById('username-field-group').style.display = info.requiresUsername ? 'flex' : 'none';
  document.getElementById('viewer-name-field-group').style.display = info.requiresUsername ? 'none' : 'flex';
}

// ================= BOOTSTRAP & AUTH =================
async function bootstrap() {
  // 1. Detectar URL amigable: /p/nombre-del-proyecto o ?proyecto=nombre
  const pathMatch = window.location.pathname.match(/^\/p\/([^\/]+)\/?$/i);
  const slugParam = pathMatch ? decodeURIComponent(pathMatch[1]) : (params.get('proyecto') || '');

  if (slugParam && !projectId) {
    try {
      const r = await fetch(`/api/client/resolve/${encodeURIComponent(slugParam)}`);
      if (r.ok) {
        const resolved = await r.json();
        projectId = resolved.projectId;
      } else {
        showLoginError(`No se encontró ningún proyecto con el enlace "/p/${slugParam}".`);
        return;
      }
    } catch {}
  }

  if (!projectId) {
    try {
      const r = await fetch('/api/projects');
      if (r.ok) {
        const projs = await r.json();
        if (projs.length > 0) {
          projectId = projs[0].id;
        }
      }
    } catch {}
  }

  if (!projectId) {
    showLoginError('No se especificó un proyecto válido en el enlace.');
    return;
  }

  try {
    const infoRes = await fetch(`/api/client/projects/${encodeURIComponent(projectId)}/info`);
    if (!infoRes.ok) {
      showLoginError('Proyecto no encontrado o enlace inválido.');
      return;
    }
    const info = await infoRes.json();
    applyPortalBranding(info);

    if (isInternalFederation) {
      viewerName = 'Administrador Principal (Interno)';
      userRole = 'Administrador Principal';
      currentUsername = 'admin-interno';
      document.title = `OpenBIM CDE Hub — ${info.projectName}`;
      const hImg = document.getElementById('header-logo-img');
      const hBadge = document.getElementById('header-brand-fallback');
      if (hImg) hImg.style.display = 'none';
      if (hBadge) hBadge.style.display = 'flex';
      const hName = document.getElementById('header-project-name');
      if (hName) hName.textContent = 'OpenBIM CDE Hub';
      const subEl = document.getElementById('header-project-sub');
      if (subEl) subEl.textContent = 'Entorno Interno · Multi-Proyecto';
      updateUserProfileUI(viewerName, userRole);
      await initHubProjectSelector();
      await tryEnterInternalFederation();
      return;
    }

    // Actualizar barra de direcciones a la URL limpia con el nombre del proyecto (/p/nombre-del-proyecto)
    if (info.slug && window.location.pathname !== `/p/${info.slug}`) {
      window.history.replaceState({}, '', `/p/${encodeURIComponent(info.slug)}`);
    }

    if (!info.enabled) {
      showLoginError('El Portal Cliente está temporalmente desactivado para este proyecto.');
      document.getElementById('btn-client-login').disabled = true;
      return;
    }

    const savedToken = sessionStorage.getItem(`cde_client_token_${projectId}`);
    const savedName = sessionStorage.getItem(`cde_client_name_${projectId}`);
    const savedRole = sessionStorage.getItem(`cde_client_role_${projectId}`);
    const savedUname = sessionStorage.getItem(`cde_client_uname_${projectId}`);
    const savedSid = sessionStorage.getItem(`cde_client_sid_${projectId}`);
    if (savedName) {
      viewerName = savedName;
      const vInput = document.getElementById('viewer-name-input');
      if (vInput) vInput.value = savedName;
    }
    if (savedRole) userRole = savedRole;
    if (savedUname) currentUsername = savedUname;
    if (savedSid) currentSessionId = savedSid;

    if (savedToken) {
      clientToken = savedToken;
      updateUserProfileUI(viewerName, userRole);
      const ok = await tryEnterPortal();
      if (ok) return;
    }
  } catch {
    showLoginError('No se pudo conectar con el servidor del CDE.');
  }
}

function showLoginError(msg) {
  const el = document.getElementById('login-error');
  el.textContent = msg;
  el.style.display = 'block';
}

let userRole = 'Cliente';
let currentUsername = '';
let currentSessionId = '';
let currentRoleFilter = 'all';
let cachedActivityLogs = [];

function logUserAction(actionType, summary) {
  if (!projectId || !currentSessionId) return;
  fetch(`/api/client/projects/${encodeURIComponent(projectId)}/activity`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({
      sessionId: currentSessionId,
      username: currentUsername,
      displayName: viewerName,
      actionType,
      summary
    })
  }).catch(() => {});
}

function updateUserProfileUI(name, role) {
  const nameEl = document.getElementById('user-display-name');
  const roleEl = document.getElementById('user-role-pill');
  const avatarEl = document.getElementById('user-avatar-badge');
  const dropNameEl = document.getElementById('dropdown-user-name');
  const dropRoleEl = document.getElementById('dropdown-user-role');
  const adminBtn = document.getElementById('btn-open-user-mgr');

  const displayName = name || 'Usuario';
  const displayRole = role || 'Cliente';

  if (nameEl) nameEl.textContent = displayName;
  if (dropNameEl) dropNameEl.textContent = displayName;
  if (dropRoleEl) dropRoleEl.textContent = displayRole;

  const initials = displayName
    .split(' ')
    .filter(Boolean)
    .map((p) => p[0])
    .slice(0, 2)
    .join('')
    .toUpperCase() || 'US';
  if (avatarEl) avatarEl.textContent = initials;

  if (roleEl) {
    roleEl.textContent = displayRole;
    roleEl.className = 'user-role-pill';
    const rLower = displayRole.toLowerCase();
    if (rLower.includes('admin')) {
      roleEl.classList.add('role-admin');
    } else if (rLower.includes('auditor')) {
      roleEl.classList.add('role-auditor');
    } else {
      roleEl.classList.add('role-client');
    }
  }

  const isAdmin = displayRole.toLowerCase().includes('admin');
  if (adminBtn) {
    adminBtn.style.display = isAdmin ? 'flex' : 'none';
  }
  const logBtn = document.getElementById('btn-open-activity-log');
  if (logBtn) {
    logBtn.style.display = isAdmin ? 'flex' : 'none';
  }

  const isClient = displayRole.toLowerCase().includes('cliente');
  const importBtn = document.getElementById('btn-import-bcf');
  if (importBtn) {
    importBtn.style.display = isClient ? 'none' : 'block';
  }
}

async function handleLoginSubmit() {
  const usernameVal = (document.getElementById('client-username-input')?.value || '').trim();
  const nameInputVal = (document.getElementById('viewer-name-input')?.value || '').trim();
  const effectiveUser = usernameVal || (nameInputVal !== 'Cliente' ? nameInputVal : '') || 'Cliente';
  const pwdVal = document.getElementById('client-password-input').value;
  document.getElementById('login-error').style.display = 'none';

  try {
    const res = await fetch(`/api/client/projects/${encodeURIComponent(projectId)}/login`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ username: effectiveUser, password: pwdVal, viewerName: effectiveUser })
    });
    const data = await res.json();
    if (!res.ok || !data.success) {
      showLoginError(data.message || 'Contraseña incorrecta.');
      return;
    }

    clientToken = data.token;
    viewerName = data.viewerName || effectiveUser;
    userRole = data.role || 'Cliente';
    currentUsername = data.username || effectiveUser;
    currentSessionId = data.sessionId || '';

    sessionStorage.setItem(`cde_client_token_${projectId}`, clientToken);
    sessionStorage.setItem(`cde_client_name_${projectId}`, viewerName);
    sessionStorage.setItem(`cde_client_role_${projectId}`, userRole);
    sessionStorage.setItem(`cde_client_uname_${projectId}`, currentUsername);
    sessionStorage.setItem(`cde_client_sid_${projectId}`, currentSessionId);

    updateUserProfileUI(viewerName, userRole);
    await tryEnterPortal();
  } catch {
    showLoginError('Error de conexión al validar el acceso.');
  }
}

async function initHubProjectSelector() {
  const sel = document.getElementById('hub-project-select');
  if (!sel) return;
  try {
    const r = await fetch('/api/projects');
    if (!r.ok) return;
    const projs = await r.json();
    if (!Array.isArray(projs) || projs.length === 0) return;

    sel.innerHTML = '';
    projs.forEach((p) => {
      const opt = document.createElement('option');
      opt.value = p.id;
      opt.textContent = `${p.name} (${p.code || p.id})`;
      if (p.id === projectId) opt.selected = true;
      sel.appendChild(opt);
    });
    sel.style.display = 'inline-block';
    sel.onchange = () => {
      window.location.href = `/federation.html?projectId=${encodeURIComponent(sel.value)}`;
    };
  } catch {}
}

async function tryEnterInternalFederation() {
  const res = await fetch(`/api/federation/${encodeURIComponent(projectId)}`);
  if (!res.ok) {
    showLoginError('No se pudo cargar el manifiesto federado interno.');
    return false;
  }

  const raw = await res.json();
  manifest = {
    projectId: raw.projectId,
    projectName: raw.projectName,
    models: (raw.models || []).map((m) => {
      const vers = (m.versions || []).map((v) => ({
        id: v.id,
        versionNumber: v.versionNumber,
        commitMessage: v.commitMessage,
        createdBy: v.createdBy,
        createdAtUtc: v.createdAtUtc,
        hasWebGeometry: v.hasWebGeometry,
        streamGeometryUrl: `/api/versions/${v.id}/web-geometry`,
        isPublishedToClient: !!v.isPublishedToClient,
        allowClientDownload: !!v.allowClientDownload,
        downloadUrl: v.allowClientDownload ? `/api/versions/${v.id}/download` : ''
      }));
      const first = vers[0];
      return {
        modelId: m.modelId,
        modelName: m.modelName,
        discipline: m.discipline,
        versionNumber: first ? first.versionNumber : 1,
        activeVersionId: first ? first.id : '',
        streamGeometryUrl: first ? first.streamGeometryUrl : '',
        commitMessage: first ? first.commitMessage : '',
        versions: vers
      };
    })
  };

  document.getElementById('login-gate').classList.add('hidden');
  updateUserProfileUI(viewerName, userRole);

  if (!viewer) {
    initViewerEngine();
    bindUiControls();
    if (portalInfo && portalInfo.theme && portalInfo.theme.isCustomFromLogo) {
      viewer.setBrandAccentColor(portalInfo.theme.primaryColor);
    }
  }

  renderModelsPanel(manifest.models || []);
  await loadAllModelsIntoViewer(manifest.models || []);
  await Promise.all([loadMeasurements(), loadIssues()]);
  return true;
}

async function tryEnterPortal() {
  const res = await fetch(`/api/client/projects/${encodeURIComponent(projectId)}/manifest`, {
    headers: { 'X-Client-Token': clientToken }
  });
  if (!res.ok) {
    sessionStorage.removeItem(`cde_client_token_${projectId}`);
    return false;
  }

  manifest = await res.json();
  document.getElementById('login-gate').classList.add('hidden');
  updateUserProfileUI(viewerName, userRole);

  if (!viewer) {
    initViewerEngine();
    bindUiControls();
    if (portalInfo && portalInfo.theme && portalInfo.theme.isCustomFromLogo) {
      viewer.setBrandAccentColor(portalInfo.theme.primaryColor);
    }
  }

  renderModelsPanel(manifest.models || []);
  await loadAllModelsIntoViewer(manifest.models || []);
  await Promise.all([loadMeasurements(), loadIssues()]);

  if (!localStorage.getItem('cde_client_tour_done_v2')) {
    setTimeout(() => startGuidedTour(), 650);
  }
  return true;
}

// ================= VIEWER ENGINE INIT =================
function initViewerEngine() {
  viewer = new BimClientViewerEngine({
    canvas: document.getElementById('viewport-canvas'),
    viewportWrap: document.getElementById('viewport-wrap'),
    viewcubeCanvas: document.getElementById('viewcube-canvas'),
    compassEl: document.getElementById('vc-compass'),
    overlayLayer: document.getElementById('overlay-3d-layer'),
    callbacks: {
      onProjectionChanged: (mode) => {
        document.getElementById('btn-proj-persp').classList.toggle('active', mode === 'perspective');
        document.getElementById('btn-proj-ortho').classList.toggle('active', mode === 'orthographic');
      },
      onLevelsUpdated: (levels, bounds) => {
        renderLevelsPanel(levels);
        syncSectionBoxSliderLimits(bounds);
      },
      onSectionBoxChanged: (box) => {
        syncSectionBoxSliderValues(box);
      },
      onSelectionChanged: (items) => {
        renderSelectionBar(items);
      },
      onMeasurementCompleted: (m) => {
        pendingMeasure = m;
        updateActiveMeasureDisplay();
      },
      onIssuePinPlaced: (pinData) => {
        setTool('select');
        openNewIssueDrawer(pinData);
      },
      onIssuePinClicked: (issue) => {
        if (issue && issue.viewpoint) viewer.restoreViewpoint(issue.viewpoint, true);
        openExistingIssueDrawer(issue);
      },
      onViewpointRestored: () => {
        updateCutSubbars();
        refreshLevelRowStates();
      }
    }
  });
}

async function loadAllModelsIntoViewer(models) {
  const banner = document.getElementById('loading-banner');
  const txt = document.getElementById('loading-text');
  banner.style.display = 'flex';
  viewer.clearModels();

  let loadedCount = 0;
  for (let i = 0; i < models.length; i++) {
    const m = models[i];
    if (!m.streamGeometryUrl) continue;
    txt.textContent = `Cargando (${i + 1}/${models.length}): ${m.modelName}...`;
    try {
      await viewer.loadModelFromUrl(
        m.modelId,
        m.modelName,
        `${m.streamGeometryUrl}?t=${Date.now()}`,
        { 'X-Client-Token': clientToken }
      );
      loadedCount++;
    } catch (e) {
      console.warn('No se pudo cargar modelo:', m.modelName, e);
    }
  }

  banner.style.display = 'none';
  if (loadedCount > 0) {
    viewer.fitCameraToAll(false);
    showToast(`${loadedCount} modelo(s) listos para revisión.`);
  } else {
    showToast('Este proyecto aún no tiene modelos 3D cargados.');
  }
}

// ================= MODELS PANEL (VIEW ONLY) =================
function renderModelsPanel(models) {
  const container = document.getElementById('client-models-list');
  container.innerHTML = '';

  if (models.length === 0) {
    container.innerHTML = `<div class="card" style="text-align:center; color:var(--text-muted);">No hay modelos publicados en este proyecto.</div>`;
    return;
  }

  const discLabels = ['ARQ', 'EST', 'MEP', 'COORD', 'SITIO'];
  models.forEach((m) => {
    const card = document.createElement('div');
    card.className = 'card';
    const dIdx = m.discipline ?? 0;
    const discTag = discLabels[dIdx] || 'BIM';

    let verOptions = '';
    (m.versions || []).forEach((v, idx) => {
      const d = new Date(v.createdAtUtc).toLocaleDateString();
      verOptions += `<option value="${v.id}" ${idx === 0 ? 'selected' : ''}>V${v.versionNumber}${idx === 0 ? ' (Actual)' : ''} · ${d}</option>`;
    });

    card.innerHTML = `
      <div class="card-row">
        <label style="display:flex; align-items:center; gap:8px; cursor:pointer; font-weight:700; min-width:0;">
          <input type="checkbox" checked data-model-vis="${m.modelId}" />
          <span style="overflow:hidden; text-overflow:ellipsis; white-space:nowrap;">${escapeHtml(m.modelName)}</span>
        </label>
        <span class="disc-badge disc-${Math.min(dIdx, 3)}">${discTag}</span>
      </div>
      <div style="font-size:11px; color:var(--text-muted);">${escapeHtml(m.commitMessage || 'Avance publicado')}</div>
      <div style="display:flex; gap:6px; align-items:center;">
        <select class="select-ctrl" style="padding:6px 9px; font-size:11.5px; flex:1;" data-model-ver="${m.modelId}">
          ${verOptions}
        </select>
        <button type="button" class="btn btn-primary btn-sm" data-model-dl="${m.modelId}" style="display:none; white-space:nowrap; padding:6px 10px;" title="Descargar archivo .rvt de esta versión">
          ⬇ .rvt
        </button>
      </div>
      ${isInternalFederation ? `
      <div style="display:flex; gap:6px; margin-top:6px;">
        <button type="button" class="btn btn-sm" data-model-pub="${m.modelId}" style="flex:1; font-size:10.5px; padding:5px 7px;" title="Autorizar o retirar esta versión en el Portal del Cliente">
          🌐 Publicar en Cliente
        </button>
        <button type="button" class="btn btn-sm" data-model-pubdl="${m.modelId}" style="font-size:10.5px; padding:5px 8px;" title="Permitir o bloquear descarga .rvt en la web">
          📥 .rvt Web
        </button>
      </div>` : ''}
    `;

    const dlBtn = card.querySelector(`[data-model-dl="${m.modelId}"]`);
    const pubBtn = card.querySelector(`[data-model-pub="${m.modelId}"]`);
    const pubDlBtn = card.querySelector(`[data-model-pubdl="${m.modelId}"]`);
    const updateDownloadBtn = (verId) => {
      const vObj = (m.versions || []).find((x) => x.id === verId);
      if (vObj && vObj.allowClientDownload && vObj.downloadUrl) {
        dlBtn.style.display = 'inline-flex';
        dlBtn.onclick = () => {
          logUserAction('Descarga .rvt', `Descargó ${m.modelName} V${vObj.versionNumber}`);
          window.location.href = isInternalFederation
            ? vObj.downloadUrl
            : `${vObj.downloadUrl}?token=${encodeURIComponent(clientToken)}`;
        };
      } else {
        dlBtn.style.display = 'none';
        dlBtn.onclick = null;
      }

      if (isInternalFederation && pubBtn && pubDlBtn && vObj) {
        pubBtn.textContent = vObj.isPublishedToClient ? '✅ En Cliente (Retirar)' : '🌐 Publicar en Cliente';
        pubBtn.classList.toggle('btn-primary', !!vObj.isPublishedToClient);
        pubBtn.onclick = async () => {
          const nextPub = !vObj.isPublishedToClient;
          const r = await fetch(`/api/projects/${encodeURIComponent(projectId)}/versions/${encodeURIComponent(vObj.id)}/publish-client`, {
            method: 'PUT',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({ publish: nextPub })
          });
          if (r.ok) {
            vObj.isPublishedToClient = nextPub;
            updateDownloadBtn(vObj.id);
            showToast(`${m.modelName} V${vObj.versionNumber}: ${nextPub ? 'PUBLICADA al Cliente' : 'RETIRADA a trabajo interno'}.`);
          }
        };

        pubDlBtn.textContent = vObj.allowClientDownload ? '🔓 .rvt Web' : '🔒 .rvt Web';
        pubDlBtn.classList.toggle('btn-primary', !!vObj.allowClientDownload);
        pubDlBtn.onclick = async () => {
          const nextAllow = !vObj.allowClientDownload;
          const r = await fetch(`/api/projects/${encodeURIComponent(projectId)}/versions/${encodeURIComponent(vObj.id)}/client-download`, {
            method: 'PUT',
            headers: { 'Content-Type': 'application/json', 'X-Client-Token': clientToken || '' },
            body: JSON.stringify({ allow: nextAllow })
          });
          if (r.ok) {
            vObj.allowClientDownload = nextAllow;
            vObj.downloadUrl = nextAllow ? `/api/versions/${vObj.id}/download` : '';
            updateDownloadBtn(vObj.id);
            showToast(`${m.modelName} V${vObj.versionNumber}: descarga web ${nextAllow ? 'HABILITADA' : 'BLOQUEADA'}.`);
          }
        };
      }
    };
    const firstVer = (m.versions || [])[0];
    if (firstVer) updateDownloadBtn(firstVer.id);

    card.querySelector(`[data-model-vis="${m.modelId}"]`).addEventListener('change', (e) => {
      viewer.setModelVisibility(m.modelId, e.target.checked);
    });

    card.querySelector(`[data-model-ver="${m.modelId}"]`).addEventListener('change', async (e) => {
      const verId = e.target.value;
      updateDownloadBtn(verId);
      const vObj = (m.versions || []).find((x) => x.id === verId);
      if (!vObj) return;
      showToast(`Cargando ${m.modelName} V${vObj.versionNumber}...`);
      try {
        await viewer.loadModelFromUrl(
          m.modelId,
          m.modelName,
          `${vObj.streamGeometryUrl}?t=${Date.now()}`,
          { 'X-Client-Token': clientToken }
        );
        showToast(`${m.modelName} actualizado a V${vObj.versionNumber}`);
      } catch {
        showToast('Esta versión no tiene geometría 3D web disponible.');
      }
    });

    container.appendChild(card);
  });
}

// ================= LEVELS PANEL =================
function renderLevelsPanel(levels) {
  const list = document.getElementById('levels-list');
  list.innerHTML = '';

  if (!levels || levels.length === 0) {
    list.innerHTML = `<div class="card" style="color:var(--text-muted); font-size:11.5px;">No se detectaron niveles en el modelo.</div>`;
    return;
  }

  const desc = [...levels].reverse();
  desc.forEach((lv) => {
    const row = document.createElement('div');
    row.className = 'level-item';
    row.dataset.levelName = lv.name;
    const isChecked = viewer.enabledLevels.has(lv.name);
    if (viewer.enabledLevels.size === 1 && isChecked) row.classList.add('isolated');

    row.innerHTML = `
      <label class="level-info" style="cursor:pointer; flex:1;">
        <input type="checkbox" ${isChecked ? 'checked' : ''} />
        <div style="min-width:0;">
          <div class="level-name">${escapeHtml(lv.name)}</div>
          <div class="level-elev">${lv.elevation >= 0 ? '+' : ''}${Number(lv.elevation).toFixed(2)} m</div>
        </div>
      </label>
      <button class="btn btn-sm" title="Ver únicamente este nivel desde arriba">Planta</button>
    `;

    row.querySelector('input').addEventListener('change', (e) => {
      viewer.toggleLevel(lv.name, e.target.checked);
      refreshLevelRowStates();
    });

    row.querySelector('button').addEventListener('click', () => {
      viewer.isolateSingleLevel(lv.name);
      viewer.lookTopDownAtActiveLevel();
      refreshLevelRowStates();
      showToast(`Nivel "${lv.name}" aislado sin obstrucciones superiores.`);
    });

    list.appendChild(row);
  });
}

function refreshLevelRowStates() {
  document.querySelectorAll('#levels-list .level-item').forEach((row) => {
    const name = row.dataset.levelName;
    const on = viewer.enabledLevels.has(name);
    row.querySelector('input').checked = on;
    row.classList.toggle('isolated', viewer.enabledLevels.size === 1 && on);
  });
}

// ================= SECTION BOX SLIDERS SYNC =================
function syncSectionBoxSliderLimits(bounds) {
  if (!bounds || bounds.isEmpty()) return;
  const pad = 2.0;
  const setLimits = (idMin, idMax, minV, maxV) => {
    const a = document.getElementById(idMin);
    const b = document.getElementById(idMax);
    a.min = (minV - pad).toFixed(1); a.max = (maxV + pad).toFixed(1);
    b.min = (minV - pad).toFixed(1); b.max = (maxV + pad).toFixed(1);
  };
  setLimits('sbox-minx', 'sbox-maxx', bounds.min.x, bounds.max.x);
  setLimits('sbox-miny', 'sbox-maxy', bounds.min.y, bounds.max.y);
  setLimits('sbox-minz', 'sbox-maxz', bounds.min.z, bounds.max.z);
  syncSectionBoxSliderValues(viewer.sectionBoxBounds);
}

function syncSectionBoxSliderValues(box) {
  const setVal = (id, lblId, v) => {
    document.getElementById(id).value = v.toFixed(1);
    document.getElementById(lblId).textContent = `${v.toFixed(1)}m`;
  };
  setVal('sbox-minx', 'lbl-sbox-minx', box.min.x);
  setVal('sbox-maxx', 'lbl-sbox-maxx', box.max.x);
  setVal('sbox-miny', 'lbl-sbox-miny', box.min.y);
  setVal('sbox-maxy', 'lbl-sbox-maxy', box.max.y);
  setVal('sbox-minz', 'lbl-sbox-minz', box.min.z);
  setVal('sbox-maxz', 'lbl-sbox-maxz', box.max.z);
}

// ================= SELECTION BAR =================
function renderSelectionBar(items) {
  const bar = document.getElementById('selection-bar');
  const title = document.getElementById('sel-title');
  const props = document.getElementById('sel-props');

  if (!items || items.length === 0) {
    bar.classList.remove('visible');
    return;
  }

  bar.classList.add('visible');
  if (items.length === 1) {
    const m = items[0].meta || {};
    title.textContent = m.name || 'Elemento Seleccionado';
    if (m.props && typeof m.props === 'object' && Object.keys(m.props).length > 0) {
      props.innerHTML = Object.entries(m.props)
        .map(([k, v]) => `<span class="prop-k">${escapeHtml(k)}:</span><span class="prop-v">${escapeHtml(v)}</span>`)
        .join('') + `<span class="prop-k">Revit ID:</span><span class="prop-v">${escapeHtml(m.id || '-')}</span>`;
    } else {
      props.innerHTML = `
        <span class="prop-k">Categoría:</span><span class="prop-v">${escapeHtml(m.cat || '-')}</span>
        <span class="prop-k">Familia / Tipo:</span><span class="prop-v">${escapeHtml([m.fam, m.type].filter(Boolean).join(' · ') || '-')}</span>
        <span class="prop-k">Nivel:</span><span class="prop-v">${escapeHtml(m.lvl || '-')}</span>
        <span class="prop-k">Revit ID:</span><span class="prop-v">${escapeHtml(m.id || '-')}</span>
      `;
    }
  } else {
    title.textContent = `${items.length} elementos seleccionados`;
    const cats = [...new Set(items.map((x) => x.meta?.cat).filter(Boolean))];
    const lvls = [...new Set(items.map((x) => x.meta?.lvl).filter(Boolean))];
    props.innerHTML = `
      <span class="prop-k">Categorías:</span><span class="prop-v">${escapeHtml(cats.slice(0, 4).join(', '))}</span>
      <span class="prop-k">Niveles:</span><span class="prop-v">${escapeHtml(lvls.slice(0, 4).join(', '))}</span>
    `;
  }
}

// ================= MEASUREMENTS =================
function updateActiveMeasureDisplay() {
  const box = document.getElementById('active-measure-box');
  if (!pendingMeasure) { box.style.display = 'none'; return; }
  box.style.display = 'block';
  const formatted = fmtDist(pendingMeasure.distanceMeters);
  document.getElementById('active-measure-val').textContent = formatted;
  document.getElementById('active-measure-deltas').textContent =
    `ΔX: ${fmtDist(pendingMeasure.dx)} · ΔY: ${fmtDist(pendingMeasure.dy)} · ΔZ (Altura): ${fmtDist(pendingMeasure.dz)}`;
  viewer.updateActiveMeasureLabel(formatted);
}

async function loadMeasurements() {
  try {
    const res = await fetch(`/api/projects/${encodeURIComponent(projectId)}/measurements`, {
      headers: { 'X-Client-Token': clientToken || '' }
    });
    if (!res.ok) return;
    savedMeasurements = await res.json();
    renderSavedMeasurements();
  } catch {}
}

function renderSavedMeasurements() {
  const list = document.getElementById('saved-measures-list');
  const badge = document.getElementById('badge-measures');
  badge.textContent = savedMeasurements.length;
  badge.style.display = savedMeasurements.length > 0 ? 'flex' : 'none';
  list.innerHTML = '';

  if (savedMeasurements.length === 0) {
    list.innerHTML = `<div style="font-size:11.5px; color:var(--text-muted); text-align:center; padding:10px;">Aún no hay medidas guardadas.</div>`;
    return;
  }

  savedMeasurements.forEach((m) => {
    const card = document.createElement('div');
    card.className = 'card';
    const valStr = fmtDist(m.distanceMeters, currentUnit);
    card.innerHTML = `
      <div class="card-row">
        <strong style="font-size:12.5px;">${escapeHtml(m.label)}</strong>
        <span style="font-weight:800; color:var(--brand-primary); font-variant-numeric:tabular-nums;">${valStr}</span>
      </div>
      <div style="font-size:10.5px; color:var(--text-muted);">Por ${escapeHtml(m.createdBy)} · ${new Date(m.createdAtUtc).toLocaleDateString()}</div>
      <div style="display:flex; gap:6px;">
        <button class="btn btn-dark btn-sm" style="flex:1;" data-go-m="${m.id}">Ir a Medida y Vista</button>
        <button class="btn btn-danger btn-sm" data-del-m="${m.id}">Eliminar</button>
      </div>
    `;
    card.querySelector(`[data-go-m="${m.id}"]`).addEventListener('click', () => {
      viewer.showSavedMeasurementIn3D(m, fmtDist(m.distanceMeters, currentUnit));
      showToast(`Vista restaurada: ${m.label}`);
    });
    card.querySelector(`[data-del-m="${m.id}"]`).addEventListener('click', async () => {
      await fetch(`/api/projects/${encodeURIComponent(projectId)}/measurements/${m.id}`, { method: 'DELETE' });
      await loadMeasurements();
    });
    list.appendChild(card);
  });
}

async function savePendingMeasurement() {
  if (!pendingMeasure) return;
  const label = document.getElementById('measure-label-input').value.trim() || `Medida ${fmtDist(pendingMeasure.distanceMeters)}`;
  const camera = viewer.captureViewpoint();

  const res = await fetch(`/api/projects/${encodeURIComponent(projectId)}/measurements`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', 'X-Client-Token': clientToken || '' },
    body: JSON.stringify({
      label,
      pointA: pendingMeasure.pointA,
      pointB: pendingMeasure.pointB,
      distanceMeters: pendingMeasure.distanceMeters,
      preferredUnit: currentUnit,
      camera,
      createdBy: viewerName
    })
  });

  if (res.ok) {
    document.getElementById('measure-label-input').value = '';
    showToast('Medición y vista de cámara guardadas.');
    await loadMeasurements();
  }
}

// ================= ACC ISSUES + BCF 2.1 =================
async function loadIssues() {
  try {
    const res = await fetch(`/api/projects/${encodeURIComponent(projectId)}/issues`, {
      headers: { 'X-Client-Token': clientToken || '' }
    });
    if (!res.ok) return;
    issues = await res.json();
    renderIssuesList();
    viewer.setIssuesForPins(issues);
  } catch {}
}

function renderIssuesList() {
  const list = document.getElementById('issues-list');
  const filterStatus = document.getElementById('issue-filter-status').value;
  const onlyMine = document.getElementById('chk-only-my-issues')?.checked || false;
  const badge = document.getElementById('badge-issues');
  badge.textContent = issues.length;
  badge.style.display = issues.length > 0 ? 'flex' : 'none';

  let filtered = filterStatus === 'all' ? issues : issues.filter((i) => i.status === filterStatus);

  if (currentRoleFilter === 'client') {
    filtered = filtered.filter((i) =>
      (i.createdBy || '').toLowerCase().includes('cliente') ||
      (i.createdBy || '').toLowerCase().includes('checkin') ||
      (i.type || '').toLowerCase().includes('cliente')
    );
  } else if (currentRoleFilter === 'audit') {
    filtered = filtered.filter((i) =>
      !(i.createdBy || '').toLowerCase().includes('cliente') &&
      !(i.createdBy || '').toLowerCase().includes('checkin')
    );
  }

  if (onlyMine && viewerName) {
    const me = viewerName.toLowerCase();
    filtered = filtered.filter((i) =>
      (i.createdBy || '').toLowerCase().includes(me) ||
      (i.assignedTo || '').toLowerCase().includes(me)
    );
  }
  list.innerHTML = '';

  if (filtered.length === 0) {
    list.innerHTML = `<div style="font-size:11.5px; color:var(--text-muted); text-align:center; padding:12px;">Sin incidencias registradas con este filtro.</div>`;
    return;
  }

  filtered.forEach((iss) => {
    const stClass = `st-${(iss.status || 'Open').replace(/\s+/g, '')}`;
    const prClass = `pr-${iss.priority || 'Media'}`;
    const isClientCreated =
      (iss.createdBy || '').toLowerCase().includes('cliente') ||
      (iss.createdBy || '').toLowerCase().includes('checkin');
    const authorRoleTag = isClientCreated ? '🏢 Cliente Check-In' : (iss.createdBy || 'Auditor BIM');

    const card = document.createElement('div');
    card.className = 'card';
    card.style.cursor = 'pointer';
    card.innerHTML = `
      <div class="card-row">
        <strong style="font-size:12.5px;">#${iss.number} · ${escapeHtml(iss.title)}</strong>
        <span class="badge ${stClass}">${escapeHtml(iss.status)}</span>
      </div>
      <div class="card-row" style="font-size:11px; color:var(--text-muted); margin-top:2px;">
        <span>${escapeHtml(iss.type)} · ${escapeHtml(iss.discipline)}</span>
        <span class="badge ${prClass}">${escapeHtml(iss.priority)}</span>
      </div>
      ${iss.location ? `<div style="font-size:11px; color:var(--brand-primary); font-weight:600; margin-top:2px;">${escapeHtml(iss.location)}</div>` : ''}
      <div class="card-row" style="font-size:10.5px; color:var(--text-muted); margin-top:3px;">
        <span class="issue-creator-badge ${isClientCreated ? 'from-client' : ''}">
          ${isClientCreated ? '🏢' : '👤'} ${escapeHtml(authorRoleTag)}
        </span>
        <span>${(iss.comments || []).length} comentario(s)</span>
      </div>
    `;
    card.addEventListener('click', () => {
      viewer.restoreViewpoint(iss.viewpoint, true);
      openExistingIssueDrawer(iss);
    });
    list.appendChild(card);
  });
}

function setIssueSnapshotPreview(srcUrl) {
  const img = document.getElementById('issue-snapshot-img');
  const empty = document.getElementById('issue-snapshot-empty');
  if (!img || !empty) return;
  if (!srcUrl) {
    img.style.display = 'none';
    img.removeAttribute('src');
    empty.style.display = 'block';
    return;
  }
  img.onload = () => {
    img.style.display = 'block';
    empty.style.display = 'none';
  };
  img.onerror = () => {
    img.style.display = 'none';
    empty.style.display = 'block';
  };
  img.src = srcUrl;
}

function openNewIssueDrawer(pinData) {
  editingIssueId = null;
  pendingPinData = pinData;

  document.getElementById('issue-drawer-title').textContent = 'Nueva Incidencia ACC';
  setIssueSnapshotPreview(pinData.snapshotBase64 || '');
  const toolsRow = document.getElementById('issue-view-tools-row');
  if (toolsRow) toolsRow.style.display = 'none';
  document.getElementById('iss-title').value = '';
  document.getElementById('iss-status').value = 'Open';
  document.getElementById('iss-priority').value = 'Media';
  document.getElementById('iss-type').value = 'Observación Cliente';
  document.getElementById('iss-discipline').value = 'Arquitectura';
  document.getElementById('iss-assigned').value = '';
  document.getElementById('iss-due').value = '';
  document.getElementById('iss-location').value = pinData.detectedLocation || '';
  document.getElementById('iss-rootcause').value = '';
  document.getElementById('iss-desc').value = '';

  const linkedEl = document.getElementById('iss-linked-elem');
  if (pinData.linkedElementName) {
    linkedEl.style.display = 'block';
    linkedEl.textContent = `Elemento vinculado: ${pinData.linkedElementName} (ID: ${pinData.linkedElementId})`;
  } else linkedEl.style.display = 'none';

  document.getElementById('btn-goto-issue-view').style.display = 'none';
  document.getElementById('btn-delete-issue').style.display = 'none';
  document.getElementById('issue-comments-section').style.display = 'none';
  document.getElementById('issue-drawer').classList.add('open');
  document.getElementById('iss-title').focus();
}

function openExistingIssueDrawer(iss) {
  editingIssueId = iss.id;
  pendingPinData = null;

  document.getElementById('issue-drawer-title').textContent = `Incidencia #${iss.number}`;
  setIssueSnapshotPreview(iss.hasSnapshot ? `${iss.snapshotUrl}?t=${Date.now()}` : '');
  const toolsRow = document.getElementById('issue-view-tools-row');
  if (toolsRow) toolsRow.style.display = 'flex';
  document.getElementById('iss-title').value = iss.title || '';
  document.getElementById('iss-status').value = iss.status || 'Open';
  document.getElementById('iss-priority').value = iss.priority || 'Media';
  document.getElementById('iss-type').value = iss.type || 'Observación Cliente';
  document.getElementById('iss-discipline').value = iss.discipline || 'Arquitectura';
  document.getElementById('iss-assigned').value = iss.assignedTo || '';
  document.getElementById('iss-due').value = iss.dueDateUtc ? iss.dueDateUtc.substring(0, 10) : '';
  document.getElementById('iss-location').value = iss.location || '';
  document.getElementById('iss-rootcause').value = iss.rootCause || '';
  document.getElementById('iss-desc').value = iss.description || '';

  const linkedEl = document.getElementById('iss-linked-elem');
  if (iss.linkedElementName) {
    linkedEl.style.display = 'block';
    linkedEl.textContent = `Elemento: ${iss.linkedElementName} (Revit ID: ${iss.linkedElementId})`;
  } else linkedEl.style.display = 'none';

  document.getElementById('btn-goto-issue-view').style.display = 'inline-flex';
  document.getElementById('btn-delete-issue').style.display = 'inline-flex';
  document.getElementById('issue-comments-section').style.display = 'flex';
  renderIssueComments(iss.comments || []);
  document.getElementById('issue-drawer').classList.add('open');
}

function renderIssueComments(comments) {
  const list = document.getElementById('issue-comments-list');
  list.innerHTML = '';
  if (comments.length === 0) {
    list.innerHTML = `<div style="font-size:11.5px; color:var(--text-muted);">Sin comentarios aún.</div>`;
    return;
  }
  comments.forEach((c) => {
    const div = document.createElement('div');
    div.className = 'comment-item';
    div.innerHTML = `
      <div class="card-row" style="font-size:10.5px; color:var(--brand-primary); margin-bottom:3px;">
        <strong>${escapeHtml(c.author)}</strong>
        <span style="color:var(--text-muted);">${new Date(c.createdAtUtc).toLocaleString()}</span>
      </div>
      <div>${escapeHtml(c.text)}</div>
    `;
    list.appendChild(div);
  });
}

async function saveCurrentIssue() {
  const title = document.getElementById('iss-title').value.trim();
  if (!title) { showToast('Ingresa un título para la incidencia.'); return; }

  const dueStr = document.getElementById('iss-due').value;
  const dueDateUtc = dueStr ? new Date(dueStr + 'T12:00:00Z').toISOString() : null;

  if (!editingIssueId && pendingPinData) {
    const payload = {
      title,
      description: document.getElementById('iss-desc').value.trim(),
      status: document.getElementById('iss-status').value,
      priority: document.getElementById('iss-priority').value,
      type: document.getElementById('iss-type').value,
      discipline: document.getElementById('iss-discipline').value,
      assignedTo: document.getElementById('iss-assigned').value.trim(),
      location: document.getElementById('iss-location').value.trim(),
      rootCause: document.getElementById('iss-rootcause').value,
      dueDateUtc,
      createdBy: viewerName,
      pinPosition: pendingPinData.pinPosition,
      pinNormal: pendingPinData.pinNormal,
      linkedModelId: pendingPinData.linkedModelId,
      linkedElementId: pendingPinData.linkedElementId,
      linkedElementGuid: pendingPinData.linkedElementGuid,
      linkedElementName: pendingPinData.linkedElementName,
      viewpoint: pendingPinData.viewpoint,
      snapshotBase64: pendingPinData.snapshotBase64
    };

    const res = await fetch(`/api/projects/${encodeURIComponent(projectId)}/issues`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', 'X-Session-Id': currentSessionId || '' },
      body: JSON.stringify(payload)
    });
    if (res.ok) {
      const created = await res.json();
      await loadIssues();
      openExistingIssueDrawer(created);
      showToast(`Incidencia #${created.number} guardada.`);
    }
  } else if (editingIssueId) {
    const payload = {
      title,
      description: document.getElementById('iss-desc').value.trim(),
      status: document.getElementById('iss-status').value,
      priority: document.getElementById('iss-priority').value,
      type: document.getElementById('iss-type').value,
      discipline: document.getElementById('iss-discipline').value,
      assignedTo: document.getElementById('iss-assigned').value.trim(),
      location: document.getElementById('iss-location').value.trim(),
      rootCause: document.getElementById('iss-rootcause').value,
      dueDateUtc
    };

    const res = await fetch(`/api/projects/${encodeURIComponent(projectId)}/issues/${editingIssueId}`, {
      method: 'PUT',
      headers: { 'Content-Type': 'application/json', 'X-Session-Id': currentSessionId || '' },
      body: JSON.stringify(payload)
    });
    if (res.ok) {
      await loadIssues();
      showToast('Incidencia actualizada.');
    }
  }
}

// ================= PANELS, TOOLS & EXCLUSIVE BOTTOM-DOCK CUT SUB-BARS =================
function openSidePane(paneKey) {
  const titles = {
    models: 'Modelos Federados',
    levels: 'Niveles del Proyecto',
    measure: 'Mediciones y Unidades',
    issues: 'Incidencias ACC y BCF'
  };
  document.getElementById('side-panel').classList.remove('collapsed');
  document.querySelectorAll('.rail-btn').forEach((b) => b.classList.toggle('active', b.dataset.pane === paneKey));
  document.querySelectorAll('.panel-pane').forEach((p) => p.classList.toggle('active', p.id === `pane-${paneKey}`));
  document.getElementById('panel-active-title').textContent = titles[paneKey] || 'Panel';
}

function setTool(tool) {
  viewer.setActiveTool(tool);

  const navBtns = {
    select: 'dock-nav-select',
    orbit: 'dock-nav-orbit',
    pan: 'dock-nav-pan',
    zoom: 'dock-nav-zoom'
  };
  Object.entries(navBtns).forEach(([k, id]) => {
    document.getElementById(id).classList.toggle('active', tool === k);
  });

  document.getElementById('dock-measure').classList.toggle('active-brand', tool === 'measure');
  document.getElementById('dock-issue').classList.toggle('active-brand', tool === 'issuePin');

  const hud = document.getElementById('context-hud');
  const title = document.getElementById('context-hud-title');
  const msg = document.getElementById('context-hud-msg');

  if (tool === 'measure') {
    hud.classList.add('visible');
    title.textContent = 'Modo Medición';
    msg.textContent = 'Haz clic izquierdo en 2 puntos del modelo (ajuste automático a vértices).';
  } else if (tool === 'issuePin') {
    hud.classList.add('visible');
    title.textContent = 'Nueva Incidencia ACC';
    msg.textContent = 'Haz clic izquierdo sobre el modelo donde deseas colocar el Pin 3D.';
  } else if (tool === 'orbit') {
    hud.classList.add('visible');
    title.textContent = 'Orbitar (O)';
    msg.textContent = 'Arrastra con clic izquierdo para rotar. También puedes usar Shift + Rueda en cualquier momento.';
  } else if (tool === 'pan') {
    hud.classList.add('visible');
    title.textContent = 'Panear (H)';
    msg.textContent = 'Arrastra con clic izquierdo para desplazar. También puedes usar Rueda + arrastrar en cualquier momento.';
  } else if (tool === 'zoom') {
    hud.classList.add('visible');
    title.textContent = 'Zoom Dinámico (Z)';
    msg.textContent = 'Arrastra arriba/abajo con clic izquierdo para acercar o alejar suavemente.';
  } else {
    hud.classList.remove('visible');
  }
}

function updateCutSubbars() {
  const mode = viewer.clipMode;
  const isPlane = mode === 'plane';
  const isBox = mode === 'box';

  document.getElementById('dock-plane').classList.toggle('active-brand', isPlane);
  document.getElementById('dock-sbox').classList.toggle('active-brand', isBox);
  document.getElementById('subbar-plane').classList.toggle('visible', isPlane);
  document.getElementById('subbar-sbox').classList.toggle('visible', isBox);

  if (!isBox) {
    document.getElementById('sbox-popover').classList.remove('visible');
    document.getElementById('btn-sbox-sliders-toggle').classList.remove('active');
  }
}

function bindUiControls() {
  // Left vertical pill rail (4 panes only)
  document.querySelectorAll('.rail-btn').forEach((btn) => {
    btn.addEventListener('click', () => {
      const key = btn.dataset.pane;
      const sidePanel = document.getElementById('side-panel');
      if (btn.classList.contains('active') && !sidePanel.classList.contains('collapsed')) {
        sidePanel.classList.add('collapsed');
      } else {
        openSidePane(key);
      }
    });
  });

  document.getElementById('btn-collapse-panel').addEventListener('click', () => {
    document.getElementById('side-panel').classList.add('collapsed');
  });

  // Top floating actions
  document.getElementById('btn-visual-mode').addEventListener('click', (e) => {
    const mode = viewer.toggleVisualMode();
    document.getElementById('lbl-visual-mode').textContent = mode === 'materials' ? 'Materiales' : 'Maqueta Blanca';
    e.currentTarget.classList.toggle('active', mode === 'clay');
  });
  document.getElementById('btn-edges-toggle').addEventListener('click', (e) => {
    const on = viewer.toggleEdges();
    e.currentTarget.classList.toggle('active', on);
  });
  document.getElementById('btn-fullscreen').addEventListener('click', () => {
    if (!document.fullscreenElement) document.documentElement.requestFullscreen();
    else document.exitFullscreen();
  });
  document.getElementById('btn-start-tour').addEventListener('click', () => startGuidedTour());

  // ViewCube Home, Projection, 4 Directional Triangles & 2 Roll 90° Buttons
  document.getElementById('btn-viewcube-home').addEventListener('click', () => viewer.fitCameraToAll(true));
  document.getElementById('btn-proj-persp').addEventListener('click', () => viewer.setProjectionMode('perspective'));
  document.getElementById('btn-proj-ortho').addEventListener('click', () => viewer.setProjectionMode('orthographic'));
  document.getElementById('btn-vc-up').addEventListener('click', () => viewer.stepOrbit(0, -45));
  document.getElementById('btn-vc-down').addEventListener('click', () => viewer.stepOrbit(0, 45));
  document.getElementById('btn-vc-left').addEventListener('click', () => viewer.stepOrbit(-45, 0));
  document.getElementById('btn-vc-right').addEventListener('click', () => viewer.stepOrbit(45, 0));
  document.getElementById('btn-vc-roll-ccw').addEventListener('click', () => viewer.rollView90(false));
  document.getElementById('btn-vc-roll-cw').addEventListener('click', () => viewer.rollView90(true));

  // Bottom Dock Navigation Modes (Revit shortcuts)
  document.getElementById('dock-nav-select').addEventListener('click', () => setTool('select'));
  document.getElementById('dock-nav-orbit').addEventListener('click', () => setTool(viewer.activeTool === 'orbit' ? 'select' : 'orbit'));
  document.getElementById('dock-nav-pan').addEventListener('click', () => setTool(viewer.activeTool === 'pan' ? 'select' : 'pan'));
  document.getElementById('dock-nav-zoom').addEventListener('click', () => setTool(viewer.activeTool === 'zoom' ? 'select' : 'zoom'));

  // Bottom Dock Exclusive Cutting Controls
  document.getElementById('dock-plane').addEventListener('click', () => {
    viewer.setClipMode(viewer.clipMode === 'plane' ? 'none' : 'plane');
    updateCutSubbars();
  });
  document.getElementById('dock-sbox').addEventListener('click', () => {
    viewer.setClipMode(viewer.clipMode === 'box' ? 'none' : 'box');
    updateCutSubbars();
  });

  // Gumball Plane floating sub-bar
  document.getElementById('btn-gumball-translate').addEventListener('click', () => {
    viewer.setGumballTransformMode('translate');
    document.getElementById('btn-gumball-translate').classList.add('active');
    document.getElementById('btn-gumball-rotate').classList.remove('active');
  });
  document.getElementById('btn-gumball-rotate').addEventListener('click', () => {
    viewer.setGumballTransformMode('rotate');
    document.getElementById('btn-gumball-rotate').classList.add('active');
    document.getElementById('btn-gumball-translate').classList.remove('active');
  });
  document.getElementById('btn-plane-flip').addEventListener('click', () => viewer.flipGumballPlane());
  document.getElementById('btn-gumball-vis').addEventListener('click', (e) => {
    const vis = viewer.toggleGumballVisibility();
    e.currentTarget.classList.toggle('active', !vis);
  });
  document.querySelectorAll('[data-plane-axis]').forEach((b) => {
    b.addEventListener('click', () => viewer.orientGumballPlane(b.dataset.planeAxis));
  });
  document.getElementById('btn-plane-off').addEventListener('click', () => {
    viewer.setClipMode('none');
    updateCutSubbars();
  });

  // Section Box floating sub-bar
  document.getElementById('btn-sbox-fit-selection').addEventListener('click', () => {
    if (!viewer.fitSectionBoxToSelection()) showToast('Selecciona uno o más elementos primero.');
    else updateCutSubbars();
  });
  document.getElementById('btn-sbox-reset').addEventListener('click', () => viewer.resetSectionBox());
  document.getElementById('btn-sbox-sliders-toggle').addEventListener('click', (e) => {
    const pop = document.getElementById('sbox-popover');
    const open = !pop.classList.contains('visible');
    pop.classList.toggle('visible', open);
    e.currentTarget.classList.toggle('active', open);
  });
  document.getElementById('btn-sbox-close-sliders').addEventListener('click', () => {
    document.getElementById('sbox-popover').classList.remove('visible');
    document.getElementById('btn-sbox-sliders-toggle').classList.remove('active');
  });
  document.getElementById('btn-sbox-off').addEventListener('click', () => {
    viewer.setClipMode('none');
    updateCutSubbars();
  });

  // Sync Hatch / Border checkboxes across both cut subbars
  function syncHatch(checked) {
    document.getElementById('chk-cut-hatch-p').checked = checked;
    document.getElementById('chk-cut-hatch-b').checked = checked;
    viewer.setCutStyleOptions({ hatch: checked });
  }
  function syncBorder(checked) {
    document.getElementById('chk-cut-border-p').checked = checked;
    document.getElementById('chk-cut-border-b').checked = checked;
    viewer.setCutStyleOptions({ border: checked });
  }
  document.getElementById('chk-cut-hatch-p').addEventListener('change', (e) => syncHatch(e.target.checked));
  document.getElementById('chk-cut-hatch-b').addEventListener('change', (e) => syncHatch(e.target.checked));
  document.getElementById('chk-cut-border-p').addEventListener('change', (e) => syncBorder(e.target.checked));
  document.getElementById('chk-cut-border-b').addEventListener('change', (e) => syncBorder(e.target.checked));

  // Section Box sliders
  ['sbox-minx', 'sbox-maxx', 'sbox-miny', 'sbox-maxy', 'sbox-minz', 'sbox-maxz'].forEach((id) => {
    document.getElementById(id).addEventListener('input', () => {
      const minV = new THREE.Vector3(
        parseFloat(document.getElementById('sbox-minx').value),
        parseFloat(document.getElementById('sbox-miny').value),
        parseFloat(document.getElementById('sbox-minz').value)
      );
      const maxV = new THREE.Vector3(
        parseFloat(document.getElementById('sbox-maxx').value),
        parseFloat(document.getElementById('sbox-maxy').value),
        parseFloat(document.getElementById('sbox-maxz').value)
      );
      viewer.setSectionBoxBounds(minV, maxV);
      syncSectionBoxSliderValues(viewer.sectionBoxBounds);
    });
  });

  // Bottom Dock Measure / Issue / Show All
  document.getElementById('dock-measure').addEventListener('click', () => {
    openSidePane('measure');
    setTool(viewer.activeTool === 'measure' ? 'select' : 'measure');
  });
  document.getElementById('dock-issue').addEventListener('click', () => {
    openSidePane('issues');
    setTool(viewer.activeTool === 'issuePin' ? 'select' : 'issuePin');
  });
  document.getElementById('dock-show-all').addEventListener('click', () => {
    viewer.showAllElements();
    refreshLevelRowStates();
    showToast('Todos los elementos y niveles restaurados.');
  });

  document.getElementById('context-hud-cancel').addEventListener('click', () => setTool('select'));

  // Shortcuts Cheat Sheet Popover
  const scPop = document.getElementById('shortcuts-popover');
  document.getElementById('btn-toggle-shortcuts').addEventListener('click', () => scPop.classList.toggle('open'));
  document.getElementById('btn-close-shortcuts').addEventListener('click', () => scPop.classList.remove('open'));

  // Levels options
  document.getElementById('chk-hide-ceilings').addEventListener('change', (e) => {
    viewer.setLevelFilterOptions({ hideTopCeilings: e.target.checked });
  });
  document.getElementById('chk-level-autocut').addEventListener('change', (e) => {
    viewer.setLevelFilterOptions({ autoCutUpper: e.target.checked });
  });
  document.getElementById('btn-levels-show-all').addEventListener('click', () => {
    viewer.showAllLevels();
    refreshLevelRowStates();
  });
  document.getElementById('btn-levels-top-view').addEventListener('click', () => viewer.lookTopDownAtActiveLevel());

  // Selection actions
  document.getElementById('btn-sel-clear').addEventListener('click', () => viewer.clearSelection());
  document.getElementById('btn-sel-isolate').addEventListener('click', () => {
    viewer.isolateSelection();
    showToast('Elementos seleccionados aislados.');
  });
  document.getElementById('btn-sel-hide').addEventListener('click', () => viewer.hideSelection());
  document.getElementById('btn-sel-zoom').addEventListener('click', () => viewer.zoomToSelection());
  document.getElementById('btn-sel-show-all').addEventListener('click', () => {
    viewer.showAllElements();
    refreshLevelRowStates();
  });

  // Measurements
  document.getElementById('measure-unit-select').addEventListener('change', (e) => {
    currentUnit = e.target.value;
    updateActiveMeasureDisplay();
    renderSavedMeasurements();
  });
  document.getElementById('btn-measure-start').addEventListener('click', () => setTool('measure'));
  document.getElementById('btn-measure-clear').addEventListener('click', () => {
    pendingMeasure = null;
    viewer.clearActiveMeasurement();
    updateActiveMeasureDisplay();
  });
  document.getElementById('btn-measure-save').addEventListener('click', savePendingMeasurement);

  // Issues
  document.getElementById('btn-new-issue-pin').addEventListener('click', () => setTool('issuePin'));
  document.getElementById('issue-filter-status').addEventListener('change', renderIssuesList);
  document.getElementById('chk-only-my-issues').addEventListener('change', renderIssuesList);
  document.getElementById('chk-show-pins').addEventListener('change', (e) => viewer.setPinsVisible(e.target.checked));
  document.getElementById('btn-import-bcf').addEventListener('click', () => document.getElementById('bcf-import-input').click());
  document.getElementById('bcf-import-input').addEventListener('change', async (e) => {
    const file = e.target.files?.[0];
    if (!file) return;
    const fd = new FormData();
    fd.append('bcfFile', file);
    fd.append('importedBy', viewerName);
    showToast(`Importando ${file.name}...`);
    try {
      const res = await fetch(`/api/projects/${encodeURIComponent(projectId)}/issues/import/bcf`, { method: 'POST', body: fd });
      if (res.ok) {
        const data = await res.json();
        await loadIssues();
        showToast(data.message || 'BCF importado.');
      } else {
        showToast('Error al importar BCF.');
      }
    } catch { showToast('Error de red al importar BCF.'); }
    e.target.value = '';
  });
  document.getElementById('btn-export-bcf').addEventListener('click', () => {
    const status = document.getElementById('issue-filter-status').value;
    logUserAction('Exportación BCF', `Exportó incidencias BCF 2.1 (filtro: ${status})`);
    window.location.href = `/api/projects/${encodeURIComponent(projectId)}/issues/export/bcf?status=${encodeURIComponent(status)}`;
    showToast('Exportando incidencias en formato estándar BCF 2.1 (.bcf)...');
  });

  document.getElementById('btn-close-issue-drawer').addEventListener('click', () => {
    document.getElementById('issue-drawer').classList.remove('open');
  });
  document.getElementById('btn-save-issue').addEventListener('click', saveCurrentIssue);
  document.getElementById('btn-goto-issue-view').addEventListener('click', () => {
    const iss = issues.find((x) => x.id === editingIssueId);
    if (iss && iss.viewpoint) viewer.restoreViewpoint(iss.viewpoint, true);
  });
  document.getElementById('btn-crop-issue-sbox')?.addEventListener('click', () => {
    const iss = issues.find((x) => x.id === editingIssueId);
    if (!iss) return;
    const hasPin = Array.isArray(iss.pinPosition) && iss.pinPosition.length >= 3 &&
      (Math.abs(iss.pinPosition[0]) + Math.abs(iss.pinPosition[1]) + Math.abs(iss.pinPosition[2]) > 1e-4);
    const focusPt = hasPin ? iss.pinPosition : iss.viewpoint?.target;
    if (!Array.isArray(focusPt) || focusPt.length < 3) {
      showToast('Esta incidencia no tiene posición 3D para recortar.');
      return;
    }
    if (viewer.fitSectionBoxAroundPoint(focusPt, 3.5)) {
      updateCutSubbars();
      showToast(`Section Box ajustado en Incidencia #${iss.number}.`);
    }
  });
  document.getElementById('btn-recapture-issue-view')?.addEventListener('click', async () => {
    if (!editingIssueId) return;
    const vp = viewer.captureViewpoint();
    const snap = viewer.captureSnapshotDataUrl();
    try {
      const res = await fetch(`/api/projects/${encodeURIComponent(projectId)}/issues/${editingIssueId}`, {
        method: 'PUT',
        headers: { 'Content-Type': 'application/json', 'X-Session-Id': currentSessionId || '' },
        body: JSON.stringify({ viewpoint: vp, snapshotBase64: snap })
      });
      if (res.ok) {
        const updated = await res.json();
        await loadIssues();
        openExistingIssueDrawer(updated);
        showToast(`Vista y captura actualizadas en Incidencia #${updated.number}.`);
      } else {
        showToast('No se pudo actualizar la captura.');
      }
    } catch {
      showToast('Error de red al guardar la captura.');
    }
  });
  document.getElementById('btn-delete-issue').addEventListener('click', async () => {
    if (!editingIssueId || !confirm('¿Eliminar esta incidencia?')) return;
    await fetch(`/api/projects/${encodeURIComponent(projectId)}/issues/${editingIssueId}`, {
      method: 'DELETE',
      headers: { 'X-Session-Id': currentSessionId || '' }
    });
    document.getElementById('issue-drawer').classList.remove('open');
    await loadIssues();
    showToast('Incidencia eliminada.');
  });
  document.getElementById('btn-add-comment').addEventListener('click', async () => {
    if (!editingIssueId) return;
    const inp = document.getElementById('iss-new-comment');
    const txt = inp.value.trim();
    if (!txt) return;
    const res = await fetch(`/api/projects/${encodeURIComponent(projectId)}/issues/${editingIssueId}/comments`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ author: viewerName, text: txt })
    });
    if (res.ok) {
      inp.value = '';
      await loadIssues();
      const updated = issues.find((x) => x.id === editingIssueId);
      if (updated) renderIssueComments(updated.comments || []);
    }
  });

  // Revit Keyboard Shortcuts (V, O, H, Z, ZE, ZS, F, M, I, P, Home, Esc)
  window.addEventListener('keydown', (e) => {
    if (e.target.tagName === 'INPUT' || e.target.tagName === 'TEXTAREA' || e.target.tagName === 'SELECT') return;
    const k = e.key.toLowerCase();
    const now = performance.now();

    // Two-key Revit shortcuts: ZE (Zoom Extents) & ZS (Zoom Selection)
    if (lastKey === 'z' && (now - lastKeyTime) < 600) {
      if (k === 'e') {
        viewer.fitCameraToAll(true);
        setTool('select');
        showToast('Zoom Extents (ZE)');
        lastKey = '';
        return;
      }
      if (k === 's') {
        viewer.zoomToSelection();
        setTool('select');
        showToast('Zoom a Selección (ZS)');
        lastKey = '';
        return;
      }
    }
    lastKey = k;
    lastKeyTime = now;

    if (e.key === 'Escape') {
      setTool('select');
      viewer.clearSelection();
    } else if (e.key === 'Home') {
      viewer.fitCameraToAll(true);
    } else if (k === 'v') {
      setTool('select');
    } else if (k === 'o') {
      setTool(viewer.activeTool === 'orbit' ? 'select' : 'orbit');
    } else if (k === 'h') {
      setTool(viewer.activeTool === 'pan' ? 'select' : 'pan');
    } else if (k === 'z') {
      setTool(viewer.activeTool === 'zoom' ? 'select' : 'zoom');
    } else if (k === 'f') {
      viewer.zoomToSelection();
    } else if (k === 'm') {
      openSidePane('measure');
      setTool('measure');
    } else if (k === 'i') {
      openSidePane('issues');
      setTool('issuePin');
    } else if (k === 'p') {
      viewer.setProjectionMode(viewer.projectionMode === 'perspective' ? 'orthographic' : 'perspective');
    }
  });
}

// ================= D5 RENDER-STYLE GUIDED TOUR (UPDATED FOR REVIT CONTROLS) =================
const TOUR_STEPS = [
  {
    target: '#shortcuts-card',
    title: 'Navegación estilo Revit + Atajos rápidos',
    desc: 'Muévete exactamente como en Autodesk Revit o usa los botones y teclas rápidas de la barra inferior en cualquier momento.',
    tip: 'Shift + Rueda = Orbitar · Rueda = Panear · Girar Rueda = Zoom · Teclas: [O] Orbitar · [H] Pan · [Z] Zoom · [ZE] Ver todo'
  },
  {
    target: '#viewcube-widget',
    title: 'Cubo de Orientación tipo Revit + Perspectiva/Paralela',
    desc: 'Haz clic en las caras del cubo, usa los 4 triángulos direccionales para girar paso a paso, los botones superiores para rotar 90° la vista y alterna entre Perspectiva y Paralela.',
    tip: 'Atajo rápido: presiona [P] para cambiar entre Perspectiva y Paralela u [Home] para volver al inicio.'
  },
  {
    target: '#dock-plane',
    title: 'Plano de Corte (Gumball) y Section Box en la barra inferior',
    desc: 'Activa el Plano de Corte o la Caja de Sección directamente desde la barra inferior. Al activarlos, aparecen sus controles flotantes con hatch gris oscuro sólido y borde grueso unificado.',
    tip: 'Arrastra las manijas arquitectónicas en cada cara de la Section Box o mueve/rota el Gumball en tiempo real.'
  },
  {
    target: '#left-rail',
    title: 'Modelos, Niveles inteligentes, Mediciones e Incidencias',
    desc: 'Desde esta barra flotante enciendes disciplinas, aíslas niveles desde arriba sin que los techos/losas superiores obstruyan la vista, guardas medidas y gestionas incidencias ACC.',
    tip: 'Al aislar un nivel con "Planta", el visor oculta cielorrasos superiores automáticamente.'
  },
  {
    target: '#viewport-canvas',
    title: 'Selección múltiple (Shift + Clic) y Aislamiento',
    desc: 'Haz clic izquierdo en cualquier elemento para inspeccionar sus parámetros Revit. Mantén Shift + Clic para seleccionar varios elementos y aislarlos o enfocarlos.',
    tip: 'Atajos: [V] Seleccionar · [F] / [ZS] Enfocar selección · [Esc] Limpiar.'
  },
  {
    target: '#dock-measure',
    title: 'Mediciones con Unidades y Vista Guardada',
    desc: 'Mide distancias exactas con ajuste automático a vértices, cambia al instante entre m, cm, mm, ft o in, y guarda la medición junto con el ángulo exacto de cámara.',
    tip: 'Atajo rápido: presiona [M] para medir 2 puntos.'
  },
  {
    target: '#dock-issue',
    title: 'Incidencias ACC con Pin 3D y Exportación BCF 2.1',
    desc: 'Coloca un Pin sobre cualquier elemento del modelo para registrar observaciones con foto y vista guardada, asignar responsable y exportar todo a archivo estándar BCF 2.1.',
    tip: 'Puedes abrir esta guía cuando quieras desde el botón "Guía" en la esquina superior.'
  }
];

let tourIndex = 0;

function startGuidedTour() {
  tourIndex = 0;
  document.getElementById('tour-overlay').classList.add('active');
  renderTourStep();
}

function endGuidedTour() {
  document.getElementById('tour-overlay').classList.remove('active');
  localStorage.setItem('cde_client_tour_done_v2', '1');
}

function renderTourStep() {
  const step = TOUR_STEPS[tourIndex];
  if (!step) return endGuidedTour();

  document.getElementById('tour-step-tag').textContent = `GUÍA INTERACTIVA · ${tourIndex + 1} / ${TOUR_STEPS.length}`;
  document.getElementById('tour-title').textContent = step.title;
  document.getElementById('tour-desc').textContent = step.desc;
  document.getElementById('tour-tip').textContent = step.tip;
  document.getElementById('tour-prev-btn').style.visibility = tourIndex === 0 ? 'hidden' : 'visible';
  document.getElementById('tour-next-btn').textContent = tourIndex === TOUR_STEPS.length - 1 ? '¡Empezar!' : 'Siguiente →';

  const targetEl = document.querySelector(step.target);
  const spot = document.getElementById('tour-spotlight');
  const card = document.getElementById('tour-card');

  let rect = { left: window.innerWidth / 2 - 120, top: window.innerHeight / 2 - 80, width: 240, height: 160 };
  if (targetEl) {
    const r = targetEl.getBoundingClientRect();
    if (step.target === '#viewport-canvas') {
      rect = { left: r.left + r.width * 0.30, top: r.top + r.height * 0.25, width: r.width * 0.40, height: r.height * 0.42 };
    } else {
      rect = { left: r.left - 6, top: r.top - 6, width: r.width + 12, height: r.height + 12 };
    }
  }

  spot.style.left = `${rect.left}px`;
  spot.style.top = `${rect.top}px`;
  spot.style.width = `${rect.width}px`;
  spot.style.height = `${rect.height}px`;

  const cardW = 348, cardH = 230, margin = 16;
  let cardLeft = rect.left + rect.width / 2 - cardW / 2;
  let cardTop = rect.top + rect.height + margin;
  if (cardTop + cardH > window.innerHeight - 14) cardTop = rect.top - cardH - margin;
  if (cardTop < 14) cardTop = 76;
  cardLeft = Math.max(14, Math.min(window.innerWidth - cardW - 14, cardLeft));

  card.style.left = `${cardLeft}px`;
  card.style.top = `${cardTop}px`;
}

document.getElementById('tour-skip-btn').addEventListener('click', endGuidedTour);
document.getElementById('tour-prev-btn').addEventListener('click', () => { if (tourIndex > 0) { tourIndex--; renderTourStep(); } });
document.getElementById('tour-next-btn').addEventListener('click', () => {
  if (tourIndex < TOUR_STEPS.length - 1) { tourIndex++; renderTourStep(); }
  else endGuidedTour();
});

document.getElementById('btn-client-login').addEventListener('click', handleLoginSubmit);
document.getElementById('client-password-input').addEventListener('keydown', (e) => {
  if (e.key === 'Enter') handleLoginSubmit();
});

// Password Show / Hide Toggle
document.getElementById('btn-pwd-toggle')?.addEventListener('click', () => {
  const pInput = document.getElementById('client-password-input');
  if (!pInput) return;
  const isPwd = pInput.type === 'password';
  pInput.type = isPwd ? 'text' : 'password';
  const eye = document.getElementById('pwd-eye-ico');
  if (eye) {
    eye.innerHTML = isPwd
      ? '<path d="M17.94 17.94A10.07 10.07 0 0 1 12 20c-7 0-11-8-11-8a18.45 18.45 0 0 1 5.06-5.94M9.9 4.24A9.12 9.12 0 0 1 12 4c7 0 11 8 11 8a18.5 18.5 0 0 1-2.16 3.19m-6.72-1.07a3 3 0 1 1-4.24-4.24"/><line x1="1" y1="1" x2="23" y2="23"/>'
      : '<path d="M1 12s4-8 11-8 11 8 11 8-4 8-11 8-11-8-11-8z"/><circle cx="12" cy="12" r="3"/>';
  }
});

// Segmented Role Filter for Issues (Todas / Cliente / Auditoría)
document.querySelectorAll('#seg-role-filter .seg-btn').forEach((btn) => {
  btn.addEventListener('click', () => {
    document.querySelectorAll('#seg-role-filter .seg-btn').forEach((b) => b.classList.remove('active'));
    btn.classList.add('active');
    currentRoleFilter = btn.getAttribute('data-role-filter') || 'all';
    renderIssuesList();
  });
});

// User Profile Menu & Logout
const userProfileWidget = document.getElementById('user-profile-widget');
const userMenuTrigger = document.getElementById('user-menu-trigger');
const userDropdownMenu = document.getElementById('user-dropdown-menu');

function toggleUserMenu(e) {
  if (e) e.stopPropagation();
  if (!userDropdownMenu) return;
  const isShown = userDropdownMenu.style.display === 'flex' || window.getComputedStyle(userDropdownMenu).display === 'flex';
  userDropdownMenu.style.display = isShown ? 'none' : 'flex';
}

if (userProfileWidget && userDropdownMenu) {
  userProfileWidget.style.cursor = 'pointer';
  userProfileWidget.addEventListener('click', toggleUserMenu);

  document.addEventListener('click', (e) => {
    if (!userDropdownMenu.contains(e.target) && !userProfileWidget.contains(e.target)) {
      userDropdownMenu.style.display = 'none';
    }
  });
}

function performLogout() {
  if (projectId && currentSessionId) {
    fetch(`/api/client/projects/${encodeURIComponent(projectId)}/logout?sessionId=${encodeURIComponent(currentSessionId)}`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ sessionId: currentSessionId })
    }).catch(() => {});
  }
  currentSessionId = '';
  sessionStorage.removeItem(`cde_client_token_${projectId}`);
  sessionStorage.removeItem(`cde_client_name_${projectId}`);
  sessionStorage.removeItem(`cde_client_role_${projectId}`);
  sessionStorage.removeItem(`cde_client_uname_${projectId}`);
  sessionStorage.removeItem(`cde_client_sid_${projectId}`);
  if (userDropdownMenu) userDropdownMenu.style.display = 'none';
  document.getElementById('login-gate').classList.remove('hidden');
  showToast('Has cerrado sesión correctamente.');
}

window.addEventListener('pagehide', () => {
  if (projectId && currentSessionId && navigator.sendBeacon) {
    navigator.sendBeacon(`/api/client/projects/${encodeURIComponent(projectId)}/logout?sessionId=${encodeURIComponent(currentSessionId)}`);
  }
});

document.getElementById('btn-user-logout')?.addEventListener('click', performLogout);
document.getElementById('btn-topbar-logout')?.addEventListener('click', performLogout);

// User Management & Activity Log Modal (Solo Administrador Principal)
function switchAdminModalTab(tabKey) {
  document.querySelectorAll('#admin-modal-tabs .seg-btn').forEach((b) => {
    b.classList.toggle('active', b.getAttribute('data-admin-tab') === tabKey);
  });
  const usersPane = document.getElementById('admin-pane-users');
  const logsPane = document.getElementById('admin-pane-logs');
  const dlPane = document.getElementById('admin-pane-downloads');
  if (usersPane) usersPane.style.display = tabKey === 'users' ? 'flex' : 'none';
  if (logsPane) logsPane.style.display = tabKey === 'logs' ? 'flex' : 'none';
  if (dlPane) dlPane.style.display = tabKey === 'downloads' ? 'flex' : 'none';
  if (tabKey === 'logs') loadActivityLogs();
  if (tabKey === 'downloads') renderAdminDownloadsTable();
}

function renderAdminDownloadsTable() {
  const tbody = document.getElementById('admin-downloads-tbody');
  if (!tbody) return;
  tbody.innerHTML = '';

  const models = (manifest && manifest.models) || [];
  if (models.length === 0) {
    tbody.innerHTML = '<tr><td colspan="4" style="text-align:center; color:var(--text-muted); padding:16px;">No hay modelos publicados.</td></tr>';
    return;
  }

  models.forEach((m) => {
    (m.versions || []).forEach((v, idx) => {
      const d = new Date(v.createdAtUtc).toLocaleDateString('es-PE');
      const tr = document.createElement('tr');
      const isAllowed = !!v.allowClientDownload;
      tr.innerHTML = `
        <td><strong>${escapeHtml(m.modelName)}</strong></td>
        <td><span class="badge st-InReview">V${v.versionNumber}${idx === 0 ? ' (Última)' : ''}</span></td>
        <td style="font-size:11.5px; color:var(--text-muted);">${escapeHtml(v.commitMessage || '-')} · ${d}</td>
        <td style="text-align:right;">
          <button type="button" class="btn btn-sm ${isAllowed ? 'btn-primary' : ''}" data-toggle-dl="${v.id}">
            ${isAllowed ? '✅ Habilitada (Desactivar)' : '🔒 Bloqueada (Habilitar)'}
          </button>
        </td>
      `;
      const btn = tr.querySelector(`[data-toggle-dl="${v.id}"]`);
      btn.addEventListener('click', async () => {
        const nextAllow = !v.allowClientDownload;
        try {
          const res = await fetch(`/api/projects/${encodeURIComponent(projectId)}/versions/${encodeURIComponent(v.id)}/client-download`, {
            method: 'PUT',
            headers: { 'Content-Type': 'application/json', 'X-Client-Token': clientToken || '' },
            body: JSON.stringify({ allow: nextAllow })
          });
          if (!res.ok) {
            showToast('No se pudo actualizar el permiso de descarga.');
            return;
          }
          v.allowClientDownload = nextAllow;
          v.downloadUrl = nextAllow
            ? (isInternalFederation ? `/api/versions/${v.id}/download` : `/api/client/projects/${projectId}/versions/${v.id}/download`)
            : '';
          renderAdminDownloadsTable();
          renderModelsPanel(manifest.models || []);
          showToast(`${m.modelName} V${v.versionNumber}: descarga ${nextAllow ? 'HABILITADA' : 'DESACTIVADA'} para todas las cuentas.`);
        } catch {
          showToast('Error de red al actualizar permiso.');
        }
      });
      tbody.appendChild(tr);
    });
  });
}

document.querySelectorAll('#admin-modal-tabs .seg-btn').forEach((btn) => {
  btn.addEventListener('click', () => switchAdminModalTab(btn.getAttribute('data-admin-tab') || 'users'));
});

document.getElementById('btn-open-user-mgr')?.addEventListener('click', () => {
  if (userDropdownMenu) userDropdownMenu.style.display = 'none';
  switchAdminModalTab('users');
  openUserManagementModal();
});

document.getElementById('btn-open-activity-log')?.addEventListener('click', () => {
  if (userDropdownMenu) userDropdownMenu.style.display = 'none';
  openUserManagementModal();
  switchAdminModalTab('logs');
});

document.getElementById('btn-refresh-activity-logs')?.addEventListener('click', loadActivityLogs);
document.getElementById('btn-export-activity-csv')?.addEventListener('click', exportActivityLogsCsv);

async function loadActivityLogs() {
  const tbody = document.getElementById('activity-logs-tbody');
  if (!tbody) return;
  tbody.innerHTML = '<tr><td colspan="6" style="text-align:center; padding:18px;">Cargando registro de sesiones...</td></tr>';

  try {
    const res = await fetch(`/api/projects/${encodeURIComponent(projectId)}/activity-logs`, {
      headers: {
        'X-Client-Token': clientToken || '',
        'X-Internal-Hub': isInternalFederation ? 'true' : 'false'
      }
    });
    if (!res.ok) {
      tbody.innerHTML = '<tr><td colspan="6" style="color:var(--danger); text-align:center; padding:14px;">Acceso restringido: solo el Administrador Principal puede consultar este registro.</td></tr>';
      return;
    }

    cachedActivityLogs = await res.json();
    tbody.innerHTML = '';

    if (cachedActivityLogs.length === 0) {
      tbody.innerHTML = '<tr><td colspan="6" style="text-align:center; color:var(--text-muted); padding:18px;">Aún no hay sesiones registradas. Las próximas conexiones aparecerán aquí automáticamente.</td></tr>';
      return;
    }

    cachedActivityLogs.forEach((s, idx) => {
      const loginDt = new Date(s.loginAtUtc);
      const dateStr = loginDt.toLocaleDateString('es-PE', { day: '2-digit', month: '2-digit', year: 'numeric' });
      const inTime = loginDt.toLocaleTimeString('es-PE', { hour: '2-digit', minute: '2-digit', second: '2-digit' });
      const outTime = s.logoutAtUtc
        ? new Date(s.logoutAtUtc).toLocaleTimeString('es-PE', { hour: '2-digit', minute: '2-digit', second: '2-digit' })
        : '<span style="color:var(--success); font-weight:700;">● En sesión</span>';

      const isAdm = (s.role || '').toLowerCase().includes('admin');
      const isAud = (s.role || '').toLowerCase().includes('auditor');
      const roleBadge = isAdm
        ? '<span class="user-role-pill role-admin">👑 Admin</span>'
        : isAud
        ? '<span class="user-role-pill role-auditor">🔍 Auditor</span>'
        : '<span class="user-role-pill role-client">🏢 Cliente</span>';

      const actions = Array.isArray(s.actions) ? s.actions : [];
      const detailRowId = `log-detail-row-${idx}`;

      const tr = document.createElement('tr');
      tr.innerHTML = `
        <td style="font-variant-numeric:tabular-nums; white-space:nowrap;">${dateStr}</td>
        <td><strong>${escapeHtml(s.displayName || s.username)}</strong><div style="font-size:10.5px; color:var(--text-muted);">${escapeHtml(s.username)}</div></td>
        <td>${roleBadge}</td>
        <td style="font-variant-numeric:tabular-nums; font-weight:600;">${inTime}</td>
        <td style="font-variant-numeric:tabular-nums;">${outTime}</td>
        <td style="text-align:right;">
          <button type="button" class="btn btn-sm" data-toggle-detail="${detailRowId}" style="padding:4px 9px; font-size:11px;">
            Desglosar (${actions.length})
          </button>
        </td>
      `;
      tbody.appendChild(tr);

      // Fila oculta de desglose de acciones (solo visible al hacer clic en Desglosar)
      const detailTr = document.createElement('tr');
      detailTr.id = detailRowId;
      detailTr.style.display = 'none';
      detailTr.style.background = 'var(--surface-subtle)';

      let actionsHtml = '';
      if (actions.length === 0) {
        actionsHtml = '<div style="font-size:11.5px; color:var(--text-muted); padding:4px 0;">Solo visualización / navegación 3D (sin modificaciones registradas).</div>';
      } else {
        actionsHtml = '<div style="display:flex; flex-direction:column; gap:5px;">' +
          actions.map((a) => {
            const t = new Date(a.timestampUtc).toLocaleTimeString('es-PE', { hour: '2-digit', minute: '2-digit', second: '2-digit' });
            return `<div style="font-size:11.5px; display:flex; gap:8px; align-items:baseline;">
              <code style="font-size:10.5px; color:var(--text-muted); white-space:nowrap;">${t}</code>
              <strong style="color:var(--brand-primary); white-space:nowrap;">[${escapeHtml(a.actionType)}]</strong>
              <span>${escapeHtml(a.summary)}</span>
            </div>`;
          }).join('') +
          '</div>';
      }

      detailTr.innerHTML = `<td colspan="6" style="padding:10px 16px;">${actionsHtml}</td>`;
      tbody.appendChild(detailTr);

      const toggleBtn = tr.querySelector(`[data-toggle-detail="${detailRowId}"]`);
      toggleBtn?.addEventListener('click', () => {
        const isOpen = detailTr.style.display !== 'none';
        detailTr.style.display = isOpen ? 'none' : 'table-row';
        toggleBtn.textContent = isOpen ? `Desglosar (${actions.length})` : `Ocultar (${actions.length})`;
      });
    });
  } catch {
    tbody.innerHTML = '<tr><td colspan="6" style="color:var(--danger); text-align:center; padding:14px;">Error al cargar el registro de sesiones.</td></tr>';
  }
}

function exportActivityLogsCsv() {
  if (!cachedActivityLogs || cachedActivityLogs.length === 0) {
    showToast('No hay sesiones registradas para exportar.');
    return;
  }
  const csvEsc = (v) => `"${String(v ?? '').replace(/"/g, '""')}"`;
  const lines = ['Fecha,Usuario,Nombre,Rol,Hora Ingreso,Hora Salida,Total Acciones,Hora Accion,Tipo Accion,Detalle Accion'];

  cachedActivityLogs.forEach((s) => {
    const loginDt = new Date(s.loginAtUtc);
    const dateStr = loginDt.toLocaleDateString('es-PE');
    const inTime = loginDt.toLocaleTimeString('es-PE');
    const outTime = s.logoutAtUtc ? new Date(s.logoutAtUtc).toLocaleTimeString('es-PE') : 'En sesion';
    const actions = Array.isArray(s.actions) ? s.actions : [];

    if (actions.length === 0) {
      lines.push([dateStr, s.username, s.displayName, s.role, inTime, outTime, 0, '', 'Visualizacion', 'Sin modificaciones'].map(csvEsc).join(','));
    } else {
      actions.forEach((a) => {
        const aTime = new Date(a.timestampUtc).toLocaleTimeString('es-PE');
        lines.push([dateStr, s.username, s.displayName, s.role, inTime, outTime, actions.length, aTime, a.actionType, a.summary].map(csvEsc).join(','));
      });
    }
  });

  const blob = new Blob(['\uFEFF' + lines.join('\r\n')], { type: 'text/csv;charset=utf-8;' });
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = `reporte_actividad_cde_${new Date().toISOString().slice(0, 10)}.csv`;
  a.click();
  URL.revokeObjectURL(url);
  showToast('Reporte CSV de sesiones y acciones descargado.');
}

document.getElementById('btn-close-user-mgr')?.addEventListener('click', () => {
  const modal = document.getElementById('user-mgr-modal');
  if (modal) modal.style.display = 'none';
});

async function openUserManagementModal() {
  const modal = document.getElementById('user-mgr-modal');
  const tbody = document.getElementById('user-mgr-tbody');
  if (!modal || !tbody) return;

  tbody.innerHTML = '<tr><td colspan="5" style="text-align:center; padding:18px;">Cargando usuarios...</td></tr>';
  modal.style.display = 'flex';

  try {
    const res = await fetch(`/api/projects/${encodeURIComponent(projectId)}/users`);
    if (!res.ok) throw new Error();
    const list = await res.json();

    tbody.innerHTML = '';
    list.forEach((u) => {
      const isAdm = (u.role || '').toLowerCase().includes('admin');
      const isAud = (u.role || '').toLowerCase().includes('auditor');
      const roleBadge = isAdm
        ? '<span class="user-role-pill role-admin">👑 Administrador Principal</span>'
        : isAud
        ? '<span class="user-role-pill role-auditor">🔍 Auditor BIM</span>'
        : '<span class="user-role-pill role-client">🏢 Cliente Check-In</span>';

      const permDesc = isAdm
        ? '<strong style="color:#B45309;">Visibilidad Total</strong> · Control absoluto de todo lo que hacen todos'
        : isAud
        ? '<strong style="color:#0F766E;">Auditoría Técnica</strong> · Ve todo lo que hace el cliente + auditoría'
        : '<strong style="color:var(--brand-primary);">Cliente</strong> · Visualización 3D y observaciones propias';

      const tr = document.createElement('tr');
      tr.innerHTML = `
        <td><code style="font-size:11.5px; font-weight:700; color:var(--brand-primary);">${escapeHtml(u.username)}</code></td>
        <td><strong>${escapeHtml(u.displayName)}</strong></td>
        <td>${roleBadge}</td>
        <td><span style="font-size:11.5px;">${permDesc}</span></td>
        <td><span style="color:var(--success); font-weight:700; font-size:11px;">● Habilitado</span></td>
      `;
      tbody.appendChild(tr);
    });
  } catch {
    tbody.innerHTML = '<tr><td colspan="5" style="color:var(--danger); text-align:center; padding:14px;">No se pudo cargar la lista de usuarios.</td></tr>';
  }
}

function escapeHtml(str) {
  return String(str ?? '')
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;');
}

bootstrap();
