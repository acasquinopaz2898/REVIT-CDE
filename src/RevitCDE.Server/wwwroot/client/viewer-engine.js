import * as THREE from 'three';
import { OrbitControls } from 'three/addons/controls/OrbitControls.js';
import { TransformControls } from 'three/addons/controls/TransformControls.js';
import { GLTFLoader } from 'three/addons/loaders/GLTFLoader.js';
import { RoomEnvironment } from 'three/addons/environments/RoomEnvironment.js';
import { LineSegments2 } from 'three/addons/lines/LineSegments2.js';
import { LineSegmentsGeometry } from 'three/addons/lines/LineSegmentsGeometry.js';
import { LineMaterial } from 'three/addons/lines/LineMaterial.js';

/**
 * Motor 3D BIM de Presentación para Clientes (Warm Minimalist Studio):
 * - Iluminación de estudio diurno suave (RoomEnvironment + ACESFilmic + aristas filtradas a 28°)
 * - Navegación nativa estilo Revit (Shift+Rueda Orbitar, Rueda Panear, Girar Rueda Zoom al cursor)
 *   + modos de 1 clic en barra inferior y atajos (V Seleccionar, O Orbitar, H Pan, Z Zoom, Home/ZE, F/ZS)
 * - ViewCube estilo Revit con triángulos direccionales, botones de rotación 90°, brújula N/E/S/O y Perspectiva/Paralela
 * - Plano de corte con Gumball + Section Box con manijas arquitectónicas refinadas (doble flecha + plano activo)
 * - Hatch gris oscuro sólido (Stencil) + contorno grueso unificado (LineSegments2)
 */
export class BimClientViewerEngine {
  constructor({ canvas, viewportWrap, viewcubeCanvas, compassEl, overlayLayer, callbacks = {} }) {
    this.canvas = canvas;
    this.wrap = viewportWrap;
    this.viewcubeCanvas = viewcubeCanvas;
    this.compassEl = compassEl;
    this.overlayLayer = overlayLayer;
    this.cb = callbacks;

    this.brandColorHex = 0x4b6a5e;

    this.scene = null;
    this.renderer = null;
    this.perspCamera = null;
    this.orthoCamera = null;
    this.camera = null;
    this.controls = null;
    this.projectionMode = 'perspective';

    this.gltfLoader = new GLTFLoader();
    this.modelGroups = new Map();
    this.modelBounds = new THREE.Box3();
    this.allLevels = [];

    this.visualMode = 'materials';
    this.showEdges = true;
    this.enableCutHatch = true;
    this.enableCutBorder = true;

    // Selection & visibility
    this.selectedKeys = new Set();
    this.selectedItems = new Map();
    this.hiddenKeys = new Set();
    this.isolatedMode = false;
    this.selectionOverlayGroup = new THREE.Group();

    // Levels anti-occlusion
    this.enabledLevels = new Set();
    this.hideTopLevelCeilings = true;
    this.autoCutUpperLevel = true;
    this.levelAutoCutPlane = null;

    // Clipping: Gumball Plane & Revit Section Box
    this.clipMode = 'none'; // 'none' | 'plane' | 'box'
    this.gumballPlane = new THREE.Plane(new THREE.Vector3(0, -1, 0), 5);
    this.gumballAnchor = null;
    this.gumballPlaneMesh = null;
    this.transformControls = null;
    this.gumballVisible = true;

    this.sectionBoxBounds = new THREE.Box3(new THREE.Vector3(-10, -2, -10), new THREE.Vector3(10, 10, 10));
    this.sectionBoxPlanes = [];
    this.sectionBoxVisual = new THREE.Group();
    this.sectionBoxHandles = [];
    this.sectionBoxFaceHighlight = null;
    this.hoveredHandle = null;
    this.draggingHandle = null;
    this.dragPlane = new THREE.Plane();
    this.dragStartHit = new THREE.Vector3();
    this.dragStartVal = 0;

    // Stencil Hatch Caps & Unified Cut Outline
    this.stencilGroup = new THREE.Group();
    this.capMeshes = [];
    this.hatchTexture = null;
    this.cutBorderGroup = new THREE.Group();
    this.cutBorderLine = null;
    this.cutBorderPendingTimer = null;

    // Active tool: 'select' | 'orbit' | 'pan' | 'zoom' | 'measure' | 'issuePin'
    this.activeTool = 'select';
    this.dynZoom = { active: false, lastY: 0 };
    this.pointerDownPos = { x: 0, y: 0 };

    // Measurements
    this.measureGroup = new THREE.Group();
    this.measurePoints = [];
    this.snapMarker = null;
    this.activeMeasureLabelEl = null;

    // Issue pins
    this.issuesData = [];
    this.showPins = true;
    this.pinElements = new Map();

    // Camera animation
    this.camAnim = null;

    // ViewCube
    this.vcScene = null;
    this.vcCamera = null;
    this.vcRenderer = null;
    this.vcCube = null;
    this.vcRaycaster = new THREE.Raycaster();
    this.vcHoveredFace = -1;

    this._initMainScene();
    this._initHatchTexture();
    this._initGumballPlane();
    this._initSectionBox();
    this._initMeasurementVisuals();
    this._initViewCube();
    this._bindEvents();
    this._animate();
  }

  setBrandAccentColor(hexString) {
    try {
      const c = new THREE.Color(hexString);
      this.brandColorHex = c.getHex();
      if (this.sectionBoxWire && this.sectionBoxWire.material) {
        this.sectionBoxWire.material.color.copy(c);
      }
      if (this.sectionBoxFaceHighlight && this.sectionBoxFaceHighlight.material) {
        this.sectionBoxFaceHighlight.material.color.copy(c);
      }
      this.sectionBoxHandles.forEach((grp) => {
        grp.userData.baseColor.copy(c);
        if (grp !== this.hoveredHandle && grp !== this.draggingHandle) {
          grp.userData.bodyMat.color.copy(c);
        }
      });
      if (this.gumballPlaneMesh && this.gumballPlaneMesh.material) {
        this.gumballPlaneMesh.material.color.copy(c);
      }
    } catch {}
  }

  _initMainScene() {
    const w = this.wrap.clientWidth || 1200;
    const h = this.wrap.clientHeight || 800;

    this.scene = new THREE.Scene();
    // Transparent canvas background lets the warm studio CSS radial backdrop shine through!
    this.scene.background = null;

    this.renderer = new THREE.WebGLRenderer({
      canvas: this.canvas,
      antialias: true,
      alpha: true,
      stencil: true,
      preserveDrawingBuffer: true,
      powerPreference: 'high-performance'
    });
    this.renderer.setSize(w, h);
    this.renderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));
    this.renderer.outputColorSpace = THREE.SRGBColorSpace;
    this.renderer.toneMapping = THREE.ACESFilmicToneMapping;
    this.renderer.toneMappingExposure = 1.06;
    this.renderer.shadowMap.enabled = true;
    this.renderer.shadowMap.type = THREE.PCFSoftShadowMap;
    this.renderer.localClippingEnabled = true;

    const pmrem = new THREE.PMREMGenerator(this.renderer);
    const roomEnv = new RoomEnvironment();
    this.scene.environment = pmrem.fromScene(roomEnv, 0.04).texture;
    roomEnv.dispose();
    pmrem.dispose();

    this.perspCamera = new THREE.PerspectiveCamera(44, w / h, 0.05, 4000);
    this.perspCamera.position.set(28, 22, 28);

    const aspect = w / h;
    const frustum = 30;
    this.orthoCamera = new THREE.OrthographicCamera(
      (-frustum * aspect) / 2, (frustum * aspect) / 2,
      frustum / 2, -frustum / 2,
      -2000, 4000
    );
    this.orthoCamera.position.copy(this.perspCamera.position);
    this.camera = this.perspCamera;

    this.controls = new OrbitControls(this.camera, this.renderer.domElement);
    this.controls.enableDamping = true;
    this.controls.dampingFactor = 0.08;
    this.controls.zoomToCursor = true;
    this.controls.screenSpacePanning = true;
    this.controls.maxDistance = 2000;
    this.controls.target.set(0, 4, 0);
    this._syncControlMouseButtons();

    // Soft Architectural Daylight Studio Lighting
    const hemi = new THREE.HemisphereLight(0xffffff, 0xd4d4cc, 0.85);
    this.scene.add(hemi);

    const sun = new THREE.DirectionalLight(0xfffaf0, 1.35);
    sun.position.set(60, 95, 50);
    sun.castShadow = true;
    sun.shadow.mapSize.width = 2048;
    sun.shadow.mapSize.height = 2048;
    sun.shadow.bias = -0.0004;
    sun.shadow.camera.near = 5;
    sun.shadow.camera.far = 350;
    const d = 75;
    sun.shadow.camera.left = -d;
    sun.shadow.camera.right = d;
    sun.shadow.camera.top = d;
    sun.shadow.camera.bottom = -d;
    this.scene.add(sun);
    this.sunLight = sun;

    const fill = new THREE.DirectionalLight(0xe2e8f0, 0.45);
    fill.position.set(-55, 40, -45);
    this.scene.add(fill);

    // Clean warm architectural floor grid
    this.gridHelper = new THREE.GridHelper(120, 60, 0xb5bab5, 0xd6d8d4);
    this.gridHelper.material.transparent = true;
    this.gridHelper.material.opacity = 0.55;
    this.scene.add(this.gridHelper);

    this.scene.add(this.selectionOverlayGroup);
    this.scene.add(this.stencilGroup);
    this.scene.add(this.cutBorderGroup);
    this.scene.add(this.sectionBoxVisual);
    this.scene.add(this.measureGroup);
  }

  _syncControlMouseButtons() {
    // Revit native defaults: Middle = Pan (and Shift+Middle dynamically switches to Orbit in pointerdown!)
    // Right-drag = Orbit fallback for users without a middle mouse button.
    // Left-drag depends on active tool (select / orbit / pan / zoom / measure / issuePin).
    let leftAction = null;
    if (this.activeTool === 'orbit') leftAction = THREE.MOUSE.ROTATE;
    else if (this.activeTool === 'pan') leftAction = THREE.MOUSE.PAN;

    this.controls.mouseButtons = {
      LEFT: leftAction,
      MIDDLE: THREE.MOUSE.PAN,
      RIGHT: THREE.MOUSE.ROTATE
    };
  }

  _initHatchTexture() {
    // Architectural dark-gray solid poché with crisp diagonal hatch lines
    const c = document.createElement('canvas');
    c.width = 64;
    c.height = 64;
    const ctx = c.getContext('2d');
    ctx.fillStyle = '#2d3238';
    ctx.fillRect(0, 0, 64, 64);
    ctx.strokeStyle = 'rgba(12, 16, 20, 0.45)';
    ctx.lineWidth = 2;
    for (let i = -64; i < 128; i += 12) {
      ctx.beginPath();
      ctx.moveTo(i, 0);
      ctx.lineTo(i + 64, 64);
      ctx.stroke();
    }
    this.hatchTexture = new THREE.CanvasTexture(c);
    this.hatchTexture.wrapS = THREE.RepeatWrapping;
    this.hatchTexture.wrapT = THREE.RepeatWrapping;
    this.hatchTexture.repeat.set(60, 60);
    this.hatchTexture.colorSpace = THREE.SRGBColorSpace;
  }

  _initGumballPlane() {
    this.gumballAnchor = new THREE.Object3D();
    this.gumballAnchor.visible = false;
    this.scene.add(this.gumballAnchor);

    const planeGeo = new THREE.PlaneGeometry(18, 18);
    const planeMat = new THREE.MeshBasicMaterial({
      color: this.brandColorHex,
      transparent: true,
      opacity: 0.08,
      side: THREE.DoubleSide,
      depthWrite: false
    });
    this.gumballPlaneMesh = new THREE.Mesh(planeGeo, planeMat);
    const borderGeo = new THREE.EdgesGeometry(planeGeo);
    const borderMat = new THREE.LineBasicMaterial({ color: this.brandColorHex, transparent: true, opacity: 0.72 });
    this.gumballPlaneMesh.add(new THREE.LineSegments(borderGeo, borderMat));
    this.gumballAnchor.add(this.gumballPlaneMesh);

    this.transformControls = new TransformControls(this.camera, this.renderer.domElement);
    this.transformControls.setSize(0.82);
    this.transformControls.visible = false;
    this.transformControls.enabled = false;
    this.transformControls.addEventListener('dragging-changed', (e) => {
      this.controls.enabled = !e.value;
      if (!e.value && this.clipMode === 'plane') {
        this._rebuildCutBorderImmediate();
      }
    });
    this.transformControls.addEventListener('objectChange', () => {
      if (this.clipMode === 'plane') {
        this._syncGumballToPlane();
        this._scheduleCutBorderRebuild();
      }
    });
    this.scene.add(this.transformControls);
  }

  // ================= REFINED ARCHITECTURAL SECTION BOX GRIPS =================
  _createRefinedGripHandle(faceInfo) {
    const grp = new THREE.Group();
    const baseColor = new THREE.Color(this.brandColorHex);

    const bodyMat = new THREE.MeshStandardMaterial({
      color: baseColor.clone(),
      roughness: 0.28,
      metalness: 0.18
    });

    const ringMat = new THREE.MeshStandardMaterial({
      color: 0xffffff,
      roughness: 0.35,
      metalness: 0.10
    });

    // Sleek central frosted white disc collar
    const collar = new THREE.Mesh(new THREE.CylinderGeometry(0.42, 0.42, 0.14, 24), ringMat);
    grp.add(collar);

    // Subtle metallic central shaft
    const shaft = new THREE.Mesh(new THREE.CylinderGeometry(0.11, 0.11, 0.78, 16), bodyMat);
    grp.add(shaft);

    // Dual opposing refined low-profile bevelled arrowheads (outward & inward along +Y / -Y)
    const tipGeo = new THREE.ConeGeometry(0.28, 0.42, 20);
    const tipOut = new THREE.Mesh(tipGeo, bodyMat);
    tipOut.position.y = 0.56;
    grp.add(tipOut);

    const tipIn = new THREE.Mesh(tipGeo, bodyMat);
    tipIn.rotation.z = Math.PI;
    tipIn.position.y = -0.56;
    grp.add(tipIn);

    // Invisible generous hit-sphere for super effortless grabbing
    const hitSphere = new THREE.Mesh(
      new THREE.SphereGeometry(0.92, 12, 12),
      new THREE.MeshBasicMaterial({ visible: false })
    );
    hitSphere.userData.parentGrip = grp;
    grp.add(hitSphere);

    grp.quaternion.setFromUnitVectors(new THREE.Vector3(0, 1, 0), faceInfo.dir);
    grp.userData = {
      sboxHandle: faceInfo,
      bodyMat,
      ringMat,
      baseColor,
      hitMesh: hitSphere
    };
    return grp;
  }

  _initSectionBox() {
    this.sectionBoxPlanes = [
      new THREE.Plane(new THREE.Vector3(-1, 0, 0), 10),
      new THREE.Plane(new THREE.Vector3(1, 0, 0), 10),
      new THREE.Plane(new THREE.Vector3(0, -1, 0), 10),
      new THREE.Plane(new THREE.Vector3(0, 1, 0), 10),
      new THREE.Plane(new THREE.Vector3(0, 0, -1), 10),
      new THREE.Plane(new THREE.Vector3(0, 0, 1), 10)
    ];

    this.sectionBoxVisual.visible = false;

    const edgeGeo = new THREE.EdgesGeometry(new THREE.BoxGeometry(1, 1, 1));
    this.sectionBoxWire = new THREE.LineSegments(
      edgeGeo,
      new THREE.LineBasicMaterial({ color: this.brandColorHex, transparent: true, opacity: 0.75 })
    );
    this.sectionBoxVisual.add(this.sectionBoxWire);

    // Translucent active face highlight plane (only appears when hovering/dragging a handle!)
    this.sectionBoxFaceHighlight = new THREE.Mesh(
      new THREE.PlaneGeometry(1, 1),
      new THREE.MeshBasicMaterial({
        color: this.brandColorHex,
        transparent: true,
        opacity: 0.14,
        side: THREE.DoubleSide,
        depthWrite: false
      })
    );
    this.sectionBoxFaceHighlight.visible = false;
    this.sectionBoxVisual.add(this.sectionBoxFaceHighlight);

    const faces = [
      { key: 'maxX', axis: 'x', dir: new THREE.Vector3(1, 0, 0) },
      { key: 'minX', axis: 'x', dir: new THREE.Vector3(-1, 0, 0) },
      { key: 'maxY', axis: 'y', dir: new THREE.Vector3(0, 1, 0) },
      { key: 'minY', axis: 'y', dir: new THREE.Vector3(0, -1, 0) },
      { key: 'maxZ', axis: 'z', dir: new THREE.Vector3(0, 0, 1) },
      { key: 'minZ', axis: 'z', dir: new THREE.Vector3(0, 0, -1) }
    ];

    faces.forEach((f) => {
      const grp = this._createRefinedGripHandle(f);
      this.sectionBoxVisual.add(grp);
      this.sectionBoxHandles.push(grp);
    });
  }

  _updateActiveFaceHighlight(gripGrp) {
    if (!this.sectionBoxFaceHighlight) return;
    if (!gripGrp) {
      this.sectionBoxFaceHighlight.visible = false;
      return;
    }
    const key = gripGrp.userData.sboxHandle.key;
    const { min, max } = this.sectionBoxBounds;
    const c = new THREE.Vector3();
    const s = new THREE.Vector3();
    this.sectionBoxBounds.getCenter(c);
    this.sectionBoxBounds.getSize(s);

    const fh = this.sectionBoxFaceHighlight;
    fh.visible = true;
    fh.rotation.set(0, 0, 0);

    if (key === 'maxX' || key === 'minX') {
      fh.position.set(key === 'maxX' ? max.x : min.x, c.y, c.z);
      fh.rotation.y = Math.PI / 2;
      fh.scale.set(Math.max(s.z, 0.1), Math.max(s.y, 0.1), 1);
    } else if (key === 'maxY' || key === 'minY') {
      fh.position.set(c.x, key === 'maxY' ? max.y : min.y, c.z);
      fh.rotation.x = Math.PI / 2;
      fh.scale.set(Math.max(s.x, 0.1), Math.max(s.z, 0.1), 1);
    } else {
      fh.position.set(c.x, c.y, key === 'maxZ' ? max.z : min.z);
      fh.scale.set(Math.max(s.x, 0.1), Math.max(s.y, 0.1), 1);
    }
  }

  _initMeasurementVisuals() {
    const snapGeo = new THREE.SphereGeometry(0.13, 16, 16);
    const snapMat = new THREE.MeshBasicMaterial({ color: 0xd97706, depthTest: false });
    this.snapMarker = new THREE.Mesh(snapGeo, snapMat);
    this.snapMarker.renderOrder = 999;
    this.snapMarker.visible = false;
    this.scene.add(this.snapMarker);
  }

  // ================= REVIT-GRADE VIEWCUBE (LIGHT STUDIO + HOVER + TRIANGLES + ROLL) =================
  _initViewCube() {
    if (!this.viewcubeCanvas) return;
    this.vcScene = new THREE.Scene();
    this.vcCamera = new THREE.PerspectiveCamera(32, 1, 0.1, 100);
    this.vcCamera.position.set(0, 0, 4.4);

    this.vcRenderer = new THREE.WebGLRenderer({
      canvas: this.viewcubeCanvas,
      antialias: true,
      alpha: true
    });
    this.vcRenderer.setSize(120, 120, false);
    this.vcRenderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));

    this.vcFaceLabels = ['DER', 'IZQ', 'SUP', 'INF', 'FRONT', 'POST'];
    this.vcFaceMaterials = this.vcFaceLabels.map((lbl, idx) => this._makeViewCubeFaceMat(lbl, idx === 2, false));

    this.vcCube = new THREE.Mesh(new THREE.BoxGeometry(1.56, 1.56, 1.56), this.vcFaceMaterials);
    this.vcScene.add(this.vcCube);

    const edges = new THREE.LineSegments(
      new THREE.EdgesGeometry(new THREE.BoxGeometry(1.58, 1.58, 1.58)),
      new THREE.LineBasicMaterial({ color: 0x9aa39f, transparent: true, opacity: 0.75 })
    );
    this.vcCube.add(edges);

    this.viewcubeCanvas.addEventListener('pointermove', (e) => {
      const rect = this.viewcubeCanvas.getBoundingClientRect();
      const ndc = new THREE.Vector2(
        ((e.clientX - rect.left) / rect.width) * 2 - 1,
        -((e.clientY - rect.top) / rect.height) * 2 + 1
      );
      this.vcRaycaster.setFromCamera(ndc, this.vcCamera);
      const hits = this.vcRaycaster.intersectObject(this.vcCube, false);
      const newIdx = hits.length > 0 ? hits[0].face.materialIndex : -1;
      if (newIdx !== this.vcHoveredFace) {
        this._setViewCubeHover(newIdx);
      }
    });

    this.viewcubeCanvas.addEventListener('pointerleave', () => {
      if (this.vcHoveredFace !== -1) this._setViewCubeHover(-1);
    });

    this.viewcubeCanvas.addEventListener('click', (e) => {
      const rect = this.viewcubeCanvas.getBoundingClientRect();
      const ndc = new THREE.Vector2(
        ((e.clientX - rect.left) / rect.width) * 2 - 1,
        -((e.clientY - rect.top) / rect.height) * 2 + 1
      );
      this.vcRaycaster.setFromCamera(ndc, this.vcCamera);
      const hits = this.vcRaycaster.intersectObject(this.vcCube, false);
      if (hits.length === 0) return;

      const localPt = this.vcCube.worldToLocal(hits[0].point.clone());
      const snap = (v) => (Math.abs(v) > 0.44 ? Math.sign(v) : 0);
      const dir = new THREE.Vector3(snap(localPt.x), snap(localPt.y), snap(localPt.z));
      if (dir.lengthSq() < 0.01) dir.copy(hits[0].face.normal);
      dir.normalize();
      this.alignCameraToDirection(dir);
    });
  }

  _setViewCubeHover(faceIdx) {
    const prev = this.vcHoveredFace;
    this.vcHoveredFace = faceIdx;
    if (prev >= 0 && prev < 6) {
      this.vcFaceMaterials[prev].dispose();
      this.vcFaceMaterials[prev] = this._makeViewCubeFaceMat(this.vcFaceLabels[prev], prev === 2, false);
    }
    if (faceIdx >= 0 && faceIdx < 6) {
      this.vcFaceMaterials[faceIdx].dispose();
      this.vcFaceMaterials[faceIdx] = this._makeViewCubeFaceMat(this.vcFaceLabels[faceIdx], faceIdx === 2, true);
    }
    this.vcCube.material = this.vcFaceMaterials;
  }

  _makeViewCubeFaceMat(label, isTop, isHover) {
    const c = document.createElement('canvas');
    c.width = 256;
    c.height = 256;
    const ctx = c.getContext('2d');

    const brandHex = '#' + this.brandColorHex.toString(16).padStart(6, '0');
    ctx.fillStyle = isHover ? brandHex : (isTop ? '#F6F7F5' : '#FFFFFF');
    ctx.fillRect(0, 0, 256, 256);

    // Subtle inner bevel frame
    ctx.strokeStyle = isHover ? '#FFFFFF' : '#E2E5E1';
    ctx.lineWidth = 8;
    ctx.strokeRect(10, 10, 236, 236);

    ctx.fillStyle = isHover ? '#FFFFFF' : '#181C1B';
    ctx.font = '700 40px "Plus Jakarta Sans", "Segoe UI", sans-serif';
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    ctx.fillText(label, 128, 130);

    const tex = new THREE.CanvasTexture(c);
    tex.colorSpace = THREE.SRGBColorSpace;
    return new THREE.MeshBasicMaterial({ map: tex });
  }

  alignCameraToDirection(dir) {
    const target = this.controls.target.clone();
    const dist = Math.max(this.camera.position.distanceTo(target), 5);
    const newPos = target.clone().addScaledVector(dir, dist);
    if (Math.abs(dir.x) < 1e-4 && Math.abs(dir.z) < 1e-4) {
      newPos.z += 0.002 * dist;
    }
    this.animateCameraTo(newPos, target, 400);
  }

  /**
   * Revit ViewCube directional triangle step (rotates camera cleanly in spherical coordinates)
   */
  stepOrbit(dAzimuthDeg, dPolarDeg) {
    const target = this.controls.target.clone();
    const offset = this.camera.position.clone().sub(target);
    const sph = new THREE.Spherical().setFromVector3(offset);
    sph.theta += THREE.MathUtils.degToRad(dAzimuthDeg);
    sph.phi = THREE.MathUtils.clamp(
      sph.phi + THREE.MathUtils.degToRad(dPolarDeg),
      0.03,
      Math.PI - 0.03
    );
    const nextPos = target.clone().add(new THREE.Vector3().setFromSpherical(sph));
    this.animateCameraTo(nextPos, target, 320);
  }

  /**
   * Revit ViewCube 90° clockwise / counter-clockwise roll (especially clean for plan views!)
   */
  rollView90(clockwise = true) {
    const sign = clockwise ? -1 : 1;
    this.stepOrbit(sign * 90, 0);
  }

  setProjectionMode(mode) {
    if (mode === this.projectionMode) return;
    const w = this.wrap.clientWidth || 1200;
    const h = this.wrap.clientHeight || 800;
    const aspect = w / h;
    const pos = this.camera.position.clone();
    const tgt = this.controls.target.clone();
    const dist = Math.max(pos.distanceTo(tgt), 0.5);

    this.projectionMode = mode;

    if (mode === 'orthographic') {
      const halfH = Math.tan(THREE.MathUtils.degToRad(this.perspCamera.fov * 0.5)) * dist;
      this.orthoCamera.left = -halfH * aspect;
      this.orthoCamera.right = halfH * aspect;
      this.orthoCamera.top = halfH;
      this.orthoCamera.bottom = -halfH;
      this.orthoCamera.zoom = 1;
      this.orthoCamera.position.copy(pos);
      this.orthoCamera.lookAt(tgt);
      this.orthoCamera.updateProjectionMatrix();
      this.camera = this.orthoCamera;
    } else {
      const visibleH = (this.orthoCamera.top - this.orthoCamera.bottom) / Math.max(this.orthoCamera.zoom, 0.01);
      const newDist = (visibleH * 0.5) / Math.tan(THREE.MathUtils.degToRad(this.perspCamera.fov * 0.5));
      const dir = pos.clone().sub(tgt).normalize();
      this.perspCamera.aspect = aspect;
      this.perspCamera.position.copy(tgt).addScaledVector(dir, Math.max(newDist, 0.5));
      this.perspCamera.lookAt(tgt);
      this.perspCamera.updateProjectionMatrix();
      this.camera = this.perspCamera;
    }

    this.controls.object = this.camera;
    this.controls.target.copy(tgt);
    this.controls.update();

    if (this.transformControls) this.transformControls.camera = this.camera;
    if (this.cb.onProjectionChanged) this.cb.onProjectionChanged(mode);
  }

  // ================= MODEL LOADING =================
  clearModels() {
    this.modelGroups.forEach((entry) => this.scene.remove(entry.group));
    this.modelGroups.clear();
    this.selectedKeys.clear();
    this.selectedItems.clear();
    this.hiddenKeys.clear();
    this.isolatedMode = false;
    this._clearSelectionOverlay();
    this.allLevels = [];
    this.enabledLevels.clear();
    this._clearStencilCaps();
    this._clearCutBorder();
  }

  async loadModelFromUrl(modelId, modelName, url, authHeaders = {}) {
    const res = await fetch(url, { headers: authHeaders });
    if (!res.ok) throw new Error(`HTTP ${res.status} al cargar ${modelName}`);
    const arrayBuffer = await res.arrayBuffer();

    return new Promise((resolve, reject) => {
      this.gltfLoader.parse(arrayBuffer, '', (gltf) => {
        if (this.modelGroups.has(modelId)) {
          this.scene.remove(this.modelGroups.get(modelId).group);
          this.modelGroups.delete(modelId);
        }

        const group = gltf.scene;
        group.name = modelName;

        const assetExtras = (gltf.parser && gltf.parser.json && gltf.parser.json.asset && gltf.parser.json.asset.extras) || {};
        const elementsMeta = Array.isArray(assetExtras.elements) ? assetExtras.elements : [];
        const modelLevels = Array.isArray(assetExtras.levels) ? assetExtras.levels : [];
        const isV2 = assetExtras.cdeSchemaVersion >= 2 && elementsMeta.length > 0;

        const meshes = [];
        group.traverse((child) => {
          if (!child.isMesh) return;
          child.castShadow = true;
          child.receiveShadow = true;

          if (!child.geometry.index) {
            const count = child.geometry.attributes.position.count;
            const idx = new Uint32Array(count);
            for (let i = 0; i < count; i++) idx[i] = i;
            child.geometry.setIndex(new THREE.BufferAttribute(idx, 1));
          }

          child.userData.originalIndexArray = new Uint32Array(child.geometry.index.array);
          child.userData.modelId = modelId;
          child.userData.modelName = modelName;
          child.userData.isV2 = isV2;

          if (!child.userData.elemRanges && child.parent && child.parent.userData && child.parent.userData.elemRanges) {
            child.userData.elemRanges = child.parent.userData.elemRanges;
            child.userData.levelName = child.parent.userData.levelName;
            child.userData.levelElevation = child.parent.userData.levelElevation;
            child.userData.catGroup = child.parent.userData.catGroup;
            child.userData.materialName = child.parent.userData.materialName;
          }

          if (child.material) {
            child.material = child.material.clone();
            child.material.side = THREE.DoubleSide;
            child.material.clipShadows = true;

            child.userData.origColor = child.material.color.clone();
            child.userData.origOpacity = child.material.opacity;
            child.userData.origTransparent = child.material.transparent;
            child.userData.origRoughness = child.material.roughness ?? 0.72;
            child.userData.origMetalness = child.material.metalness ?? 0.05;

            if (child.material.transparent || child.material.opacity < 0.99) {
              child.material.depthWrite = false;
            }
          }

          // Clean architectural feature edges (welded vertices + crease-only, eliminates stair/wall triangulation diagonals)
          try {
            const edgeGeo = this._buildCleanArchitecturalEdges(child.geometry, 28);
            if (edgeGeo) {
              const edgeMat = new THREE.LineBasicMaterial({
                color: 0x1e2523,
                transparent: true,
                opacity: 0.36
              });
              const edges = new THREE.LineSegments(edgeGeo, edgeMat);
              edges.userData.isCadEdge = true;
              edges.visible = this.showEdges;
              child.add(edges);
            }
          } catch {}

          this._applyVisualModeToMesh(child);
          meshes.push(child);
        });

        this.scene.add(group);
        this.modelGroups.set(modelId, {
          id: modelId,
          name: modelName,
          group,
          meshes,
          isV2,
          elementsMeta,
          levels: modelLevels
        });

        this._recomputeGlobalBoundsAndLevels();
        this._applyActiveClippingToAllMeshes();
        resolve({ modelId, isV2, levels: modelLevels, elementCount: elementsMeta.length });
      }, reject);
    });
  }

  _buildCleanArchitecturalEdges(geometry, thresholdDeg = 28) {
    const posAttr = geometry.attributes.position;
    if (!posAttr || posAttr.count < 3) return null;

    const indexAttr = geometry.index;
    const triCount = indexAttr ? Math.floor(indexAttr.count / 3) : Math.floor(posAttr.count / 3);
    if (triCount === 0) return null;

    const thresholdDot = Math.cos(THREE.MathUtils.degToRad(thresholdDeg));
    const precision = 500; // 2mm weld tolerance for Revit triangulated faces

    const quantKey = (x, y, z) =>
      `${Math.round(x * precision)},${Math.round(y * precision)},${Math.round(z * precision)}`;

    const edgeMap = new Map();
    const a = new THREE.Vector3(), b = new THREE.Vector3(), c = new THREE.Vector3();
    const ab = new THREE.Vector3(), ac = new THREE.Vector3(), n = new THREE.Vector3();

    const addEdge = (k1, k2, p1x, p1y, p1z, p2x, p2y, p2z, nx, ny, nz) => {
      if (k1 === k2) return;
      const key = k1 < k2 ? `${k1}|${k2}` : `${k2}|${k1}`;
      let entry = edgeMap.get(key);
      if (!entry) {
        edgeMap.set(key, {
          p1x, p1y, p1z, p2x, p2y, p2z,
          nx, ny, nz,
          count: 1,
          isCrease: false
        });
      } else {
        entry.count++;
        if (!entry.isCrease) {
          const dot = entry.nx * nx + entry.ny * ny + entry.nz * nz;
          if (Math.abs(dot) <= thresholdDot) {
            entry.isCrease = true;
          }
        }
      }
    };

    for (let t = 0; t < triCount; t++) {
      const i0 = indexAttr ? indexAttr.getX(t * 3) : t * 3;
      const i1 = indexAttr ? indexAttr.getX(t * 3 + 1) : t * 3 + 1;
      const i2 = indexAttr ? indexAttr.getX(t * 3 + 2) : t * 3 + 2;

      a.fromBufferAttribute(posAttr, i0);
      b.fromBufferAttribute(posAttr, i1);
      c.fromBufferAttribute(posAttr, i2);

      ab.subVectors(b, a);
      ac.subVectors(c, a);
      n.crossVectors(ab, ac);
      const lenSq = n.lengthSq();
      if (lenSq < 1e-12) continue;
      n.divideScalar(Math.sqrt(lenSq));

      const k0 = quantKey(a.x, a.y, a.z);
      const k1 = quantKey(b.x, b.y, b.z);
      const k2 = quantKey(c.x, c.y, c.z);

      addEdge(k0, k1, a.x, a.y, a.z, b.x, b.y, b.z, n.x, n.y, n.z);
      addEdge(k1, k2, b.x, b.y, b.z, c.x, c.y, c.z, n.x, n.y, n.z);
      addEdge(k2, k0, c.x, c.y, c.z, a.x, a.y, a.z, n.x, n.y, n.z);
    }

    const verts = [];
    edgeMap.forEach((e) => {
      // Solo dibujar aristas reales (2+ caras con quiebre >= thresholdDeg), descartando diagonales coplanares y T-junctions
      if (e.count >= 2 && e.isCrease) {
        verts.push(e.p1x, e.p1y, e.p1z, e.p2x, e.p2y, e.p2z);
      }
    });

    if (verts.length === 0) return null;
    const edgeGeo = new THREE.BufferGeometry();
    edgeGeo.setAttribute('position', new THREE.Float32BufferAttribute(verts, 3));
    return edgeGeo;
  }

  setModelVisibility(modelId, visible) {
    const entry = this.modelGroups.get(modelId);
    if (!entry) return;
    entry.group.visible = visible;
    this._rebuildStencilMeshes();
    this._scheduleCutBorderRebuild();
  }

  _recomputeGlobalBoundsAndLevels() {
    this.modelBounds.makeEmpty();
    const levelMap = new Map();

    this.modelGroups.forEach((entry) => {
      const b = new THREE.Box3().setFromObject(entry.group);
      if (!b.isEmpty()) this.modelBounds.union(b);

      if (entry.levels && entry.levels.length > 0) {
        entry.levels.forEach((lv) => {
          const key = `${lv.name}_${Math.round(lv.elevation * 100)}`;
          if (!levelMap.has(key)) levelMap.set(key, { name: lv.name, elevation: lv.elevation });
        });
      }
    });

    if (this.modelBounds.isEmpty()) {
      this.modelBounds.set(new THREE.Vector3(-10, 0, -10), new THREE.Vector3(10, 10, 10));
    }

    if (levelMap.size === 0 && !this.modelBounds.isEmpty()) {
      const minY = this.modelBounds.min.y;
      const maxY = this.modelBounds.max.y;
      const height = Math.max(maxY - minY, 3.0);
      const step = 3.2;
      const count = Math.max(1, Math.min(20, Math.ceil(height / step)));
      for (let i = 0; i < count; i++) {
        const elev = Number((minY + i * step).toFixed(2));
        const name = `Nivel ${i + 1}`;
        levelMap.set(name, { name, elevation: elev, isSynthetic: true });
      }
    }

    this.allLevels = Array.from(levelMap.values()).sort((a, b) => a.elevation - b.elevation);
    this.enabledLevels = new Set(this.allLevels.map((l) => l.name));

    const center = new THREE.Vector3();
    const size = new THREE.Vector3();
    this.modelBounds.getCenter(center);
    this.modelBounds.getSize(size);
    const maxDim = Math.max(size.x, size.y, size.z, 10);

    if (this.gridHelper) {
      this.gridHelper.position.set(center.x, this.modelBounds.min.y - 0.02, center.z);
      const scale = Math.max(1, maxDim / 45);
      this.gridHelper.scale.set(scale, 1, scale);
    }

    if (this.sunLight) {
      const r = maxDim * 1.1;
      this.sunLight.position.set(center.x + r, center.y + r * 1.4, center.z + r * 0.8);
      this.sunLight.target.position.copy(center);
      this.sunLight.target.updateMatrixWorld();
      this.sunLight.shadow.camera.left = -r;
      this.sunLight.shadow.camera.right = r;
      this.sunLight.shadow.camera.top = r;
      this.sunLight.shadow.camera.bottom = -r;
      this.sunLight.shadow.camera.far = r * 5;
      this.sunLight.shadow.camera.updateProjectionMatrix();
    }

    const pad = Math.max(maxDim * 0.03, 0.3);
    this.sectionBoxBounds.copy(this.modelBounds).expandByScalar(pad);
    this._syncSectionBoxPlanesAndVisuals();

    if (this.gumballPlaneMesh) {
      const s = Math.max(maxDim * 0.06, 0.8);
      this.gumballPlaneMesh.scale.set(s, s, 1);
    }

    if (this.cb.onLevelsUpdated) {
      this.cb.onLevelsUpdated(this.allLevels, this.modelBounds);
    }
  }

  fitCameraToAll(animate = true) {
    if (this.modelBounds.isEmpty()) return;
    this.fitCameraToBox(this.modelBounds, animate);
  }

  fitCameraToBox(box, animate = true) {
    if (!box || box.isEmpty()) return;
    const center = new THREE.Vector3();
    const size = new THREE.Vector3();
    box.getCenter(center);
    box.getSize(size);
    const maxDim = Math.max(size.x, size.y, size.z, 3);
    const fov = THREE.MathUtils.degToRad(this.perspCamera.fov);
    const dist = (maxDim / 2 / Math.tan(fov / 2)) * 1.55;
    const targetPos = new THREE.Vector3(center.x + dist * 0.68, center.y + dist * 0.52, center.z + dist * 0.68);

    if (animate) this.animateCameraTo(targetPos, center, 440);
    else {
      this.camera.position.copy(targetPos);
      this.controls.target.copy(center);
      this.controls.update();
    }
  }

  animateCameraTo(targetPos, targetLookAt, durationMs = 420) {
    this.camAnim = {
      startTime: performance.now(),
      duration: durationMs,
      fromPos: this.camera.position.clone(),
      toPos: targetPos.clone(),
      fromTarget: this.controls.target.clone(),
      toTarget: targetLookAt.clone()
    };
  }

  // ================= VISUAL MODES =================
  toggleVisualMode() {
    this.visualMode = this.visualMode === 'materials' ? 'clay' : 'materials';
    this.modelGroups.forEach((entry) => entry.meshes.forEach((m) => this._applyVisualModeToMesh(m)));
    return this.visualMode;
  }

  toggleEdges() {
    this.showEdges = !this.showEdges;
    this.modelGroups.forEach((entry) => {
      entry.meshes.forEach((m) => {
        m.children.forEach((c) => {
          if (c.userData && c.userData.isCadEdge) c.visible = this.showEdges;
        });
      });
    });
    return this.showEdges;
  }

  _applyVisualModeToMesh(mesh) {
    if (!mesh.material || !mesh.userData.origColor) return;
    if (this.visualMode === 'materials') {
      mesh.material.color.copy(mesh.userData.origColor);
      mesh.material.opacity = mesh.userData.origOpacity;
      mesh.material.transparent = mesh.userData.origTransparent;
      mesh.material.roughness = mesh.userData.origRoughness;
      mesh.material.metalness = mesh.userData.origMetalness;
    } else {
      if (mesh.userData.origTransparent || mesh.userData.origOpacity < 0.9) {
        mesh.material.color.setHex(0x9ec5d6);
        mesh.material.opacity = 0.28;
        mesh.material.transparent = true;
      } else {
        mesh.material.color.setHex(0xf4f4f0);
        mesh.material.opacity = 1.0;
        mesh.material.transparent = false;
        mesh.material.roughness = 0.85;
        mesh.material.metalness = 0.02;
      }
    }
    mesh.material.needsUpdate = true;
  }

  // ================= LEVELS (ANTI-OCCLUSION FROM ABOVE) =================
  setLevelFilterOptions({ hideTopCeilings, autoCutUpper }) {
    if (typeof hideTopCeilings === 'boolean') this.hideTopLevelCeilings = hideTopCeilings;
    if (typeof autoCutUpper === 'boolean') this.autoCutUpperLevel = autoCutUpper;
    this._applyLevelFiltering();
  }

  toggleLevel(levelName, enabled) {
    if (enabled) this.enabledLevels.add(levelName);
    else this.enabledLevels.delete(levelName);
    this._applyLevelFiltering();
  }

  isolateSingleLevel(levelName) {
    this.enabledLevels = new Set([levelName]);
    this._applyLevelFiltering();
  }

  showAllLevels() {
    this.enabledLevels = new Set(this.allLevels.map((l) => l.name));
    this._applyLevelFiltering();
  }

  lookTopDownAtActiveLevel() {
    if (this.modelBounds.isEmpty()) return;
    const center = new THREE.Vector3();
    const size = new THREE.Vector3();
    this.modelBounds.getCenter(center);
    this.modelBounds.getSize(size);

    const active = this.allLevels.filter((l) => this.enabledLevels.has(l.name));
    const focusY = active.length > 0 ? active[active.length - 1].elevation + 1.2 : center.y;
    const dist = Math.max(size.x, size.z, 12) * 1.45;
    const lookAt = new THREE.Vector3(center.x, focusY, center.z);
    const pos = new THREE.Vector3(center.x, focusY + dist, center.z + 0.01 * dist);
    this.animateCameraTo(pos, lookAt, 460);
  }

  _applyLevelFiltering() {
    const allActive = this.enabledLevels.size === this.allLevels.length;
    const activeSorted = this.allLevels.filter((l) => this.enabledLevels.has(l.name));
    const highestActive = activeSorted.length > 0 ? activeSorted[activeSorted.length - 1] : null;
    const highestIdx = highestActive ? this.allLevels.findIndex((l) => l.name === highestActive.name) : -1;
    const nextUpperLevel = highestIdx >= 0 && highestIdx < this.allLevels.length - 1
      ? this.allLevels[highestIdx + 1]
      : null;

    if (!allActive && this.autoCutUpperLevel && highestActive) {
      const cutY = nextUpperLevel ? nextUpperLevel.elevation - 0.18 : this.modelBounds.max.y + 0.5;
      this.levelAutoCutPlane = new THREE.Plane(new THREE.Vector3(0, -1, 0), cutY);
    } else {
      this.levelAutoCutPlane = null;
    }

    this.modelGroups.forEach((entry) => {
      if (entry.isV2) {
        entry.meshes.forEach((mesh) => {
          const lvlName = mesh.userData.levelName;
          const catGroup = mesh.userData.catGroup;

          if (allActive) { mesh.visible = true; return; }
          if (!this.enabledLevels.has(lvlName)) { mesh.visible = false; return; }
          if (this.hideTopLevelCeilings && highestActive && lvlName === highestActive.name &&
              (catGroup === 'Ceilings' || catGroup === 'Roofs')) {
            mesh.visible = false;
            return;
          }
          mesh.visible = true;
        });
      }
    });

    this._applyActiveClippingToAllMeshes();
    this._rebuildStencilMeshes();
    this._scheduleCutBorderRebuild();
  }

  // ================= CLIPPING: GUMBALL PLANE & SECTION BOX =================
  setClipMode(mode) {
    this.clipMode = mode;

    const isPlane = mode === 'plane';
    this.gumballAnchor.visible = isPlane && this.gumballVisible;
    this.transformControls.visible = isPlane && this.gumballVisible;
    this.transformControls.enabled = isPlane && this.gumballVisible;
    if (isPlane) {
      this.transformControls.attach(this.gumballAnchor);
      if (this.gumballAnchor.position.lengthSq() < 1e-6 && !this.modelBounds.isEmpty()) {
        const c = new THREE.Vector3();
        this.modelBounds.getCenter(c);
        this.gumballAnchor.position.copy(c);
        this.orientGumballPlane('y');
      }
      this._syncGumballToPlane();
    } else {
      this.transformControls.detach();
    }

    const isBox = mode === 'box';
    this.sectionBoxVisual.visible = isBox;
    if (!isBox) this._updateActiveFaceHighlight(null);
    if (isBox) this._syncSectionBoxPlanesAndVisuals();

    this._applyActiveClippingToAllMeshes();
    this._rebuildStencilMeshes();
    this._rebuildCutBorderImmediate();
  }

  setGumballTransformMode(tMode) {
    if (this.transformControls) this.transformControls.setMode(tMode);
  }

  toggleGumballVisibility() {
    this.gumballVisible = !this.gumballVisible;
    if (this.clipMode === 'plane') {
      this.gumballAnchor.visible = this.gumballVisible;
      this.transformControls.visible = this.gumballVisible;
      this.transformControls.enabled = this.gumballVisible;
    }
    return this.gumballVisible;
  }

  orientGumballPlane(axis) {
    const c = new THREE.Vector3();
    if (!this.modelBounds.isEmpty()) this.modelBounds.getCenter(c);
    this.gumballAnchor.position.copy(c);
    if (axis === 'y') this.gumballAnchor.rotation.set(Math.PI / 2, 0, 0);
    else if (axis === 'x') this.gumballAnchor.rotation.set(0, -Math.PI / 2, 0);
    else this.gumballAnchor.rotation.set(0, Math.PI, 0);
    this._syncGumballToPlane();
    this._rebuildStencilMeshes();
    this._rebuildCutBorderImmediate();
  }

  flipGumballPlane() {
    this.gumballAnchor.rotateX(Math.PI);
    this._syncGumballToPlane();
    this._rebuildStencilMeshes();
    this._rebuildCutBorderImmediate();
  }

  _syncGumballToPlane() {
    this.gumballAnchor.updateMatrixWorld(true);
    const normal = new THREE.Vector3(0, 0, 1).applyQuaternion(this.gumballAnchor.quaternion).normalize();
    this.gumballPlane.setFromNormalAndCoplanarPoint(normal, this.gumballAnchor.position);
    this._updateCapMeshTransforms();
  }

  setSectionBoxBounds(minVec, maxVec) {
    const eps = 0.25;
    this.sectionBoxBounds.min.set(
      Math.min(minVec.x, maxVec.x - eps),
      Math.min(minVec.y, maxVec.y - eps),
      Math.min(minVec.z, maxVec.z - eps)
    );
    this.sectionBoxBounds.max.set(
      Math.max(maxVec.x, minVec.x + eps),
      Math.max(maxVec.y, minVec.y + eps),
      Math.max(maxVec.z, minVec.z + eps)
    );
    this._syncSectionBoxPlanesAndVisuals();
    this._scheduleCutBorderRebuild();
  }

  resetSectionBox() {
    const size = new THREE.Vector3();
    this.modelBounds.getSize(size);
    const pad = Math.max(Math.max(size.x, size.y, size.z) * 0.03, 0.3);
    this.sectionBoxBounds.copy(this.modelBounds).expandByScalar(pad);
    this._syncSectionBoxPlanesAndVisuals();
    this._rebuildCutBorderImmediate();
    if (this.cb.onSectionBoxChanged) this.cb.onSectionBoxChanged(this.sectionBoxBounds);
  }

  fitSectionBoxToSelection() {
    const box = this.getSelectionBoundingBox();
    if (!box || box.isEmpty()) return false;
    box.expandByScalar(0.8);
    this.sectionBoxBounds.copy(box);
    if (this.clipMode !== 'box') this.setClipMode('box');
    else {
      this._syncSectionBoxPlanesAndVisuals();
      this._rebuildCutBorderImmediate();
    }
    if (this.cb.onSectionBoxChanged) this.cb.onSectionBoxChanged(this.sectionBoxBounds);
    this.fitCameraToBox(box, true);
    return true;
  }

  _syncSectionBoxPlanesAndVisuals() {
    const { min, max } = this.sectionBoxBounds;
    this.sectionBoxPlanes[0].set(new THREE.Vector3(-1, 0, 0), max.x);
    this.sectionBoxPlanes[1].set(new THREE.Vector3(1, 0, 0), -min.x);
    this.sectionBoxPlanes[2].set(new THREE.Vector3(0, -1, 0), max.y);
    this.sectionBoxPlanes[3].set(new THREE.Vector3(0, 1, 0), -min.y);
    this.sectionBoxPlanes[4].set(new THREE.Vector3(0, 0, -1), max.z);
    this.sectionBoxPlanes[5].set(new THREE.Vector3(0, 0, 1), -min.z);

    const center = new THREE.Vector3();
    const size = new THREE.Vector3();
    this.sectionBoxBounds.getCenter(center);
    this.sectionBoxBounds.getSize(size);

    this.sectionBoxWire.position.copy(center);
    this.sectionBoxWire.scale.set(Math.max(size.x, 0.05), Math.max(size.y, 0.05), Math.max(size.z, 0.05));

    const handleScale = Math.max(0.55, Math.min(2.0, Math.max(size.x, size.y, size.z) * 0.028));
    const offset = 0.25 * handleScale;

    this.sectionBoxHandles.forEach((h) => {
      const key = h.userData.sboxHandle.key;
      const hoverMul = (h === this.hoveredHandle || h === this.draggingHandle) ? 1.18 : 1.0;
      h.scale.setScalar(handleScale * hoverMul);
      if (key === 'maxX') h.position.set(max.x + offset, center.y, center.z);
      if (key === 'minX') h.position.set(min.x - offset, center.y, center.z);
      if (key === 'maxY') h.position.set(center.x, max.y + offset, center.z);
      if (key === 'minY') h.position.set(center.x, min.y - offset, center.z);
      if (key === 'maxZ') h.position.set(center.x, center.y, max.z + offset);
      if (key === 'minZ') h.position.set(center.x, center.y, min.z - offset);
    });

    if (this.draggingHandle || this.hoveredHandle) {
      this._updateActiveFaceHighlight(this.draggingHandle || this.hoveredHandle);
    }

    this._updateCapMeshTransforms();
  }

  getActiveClippingPlanes() {
    const planes = [];
    if (this.clipMode === 'plane') planes.push(this.gumballPlane);
    else if (this.clipMode === 'box') planes.push(...this.sectionBoxPlanes);
    if (this.levelAutoCutPlane) planes.push(this.levelAutoCutPlane);
    return planes;
  }

  _applyActiveClippingToAllMeshes() {
    const planes = this.getActiveClippingPlanes();
    this.modelGroups.forEach((entry) => {
      entry.meshes.forEach((mesh) => {
        if (mesh.material) {
          mesh.material.clippingPlanes = planes;
          mesh.material.needsUpdate = true;
        }
        mesh.children.forEach((c) => {
          if (c.userData && c.userData.isCadEdge && c.material) c.material.clippingPlanes = planes;
        });
      });
    });
    this.selectionOverlayGroup.traverse((c) => {
      if (c.material) c.material.clippingPlanes = planes;
    });
  }

  // ================= STENCIL DARK-GRAY HATCH CAP + UNIFIED THICK CUT OUTLINE =================
  setCutStyleOptions({ hatch, border }) {
    if (typeof hatch === 'boolean') this.enableCutHatch = hatch;
    if (typeof border === 'boolean') this.enableCutBorder = border;
    this._rebuildStencilMeshes();
    this._rebuildCutBorderImmediate();
  }

  _clearStencilCaps() {
    while (this.stencilGroup.children.length > 0) {
      const obj = this.stencilGroup.children[0];
      this.stencilGroup.remove(obj);
      if (obj.material) obj.material.dispose();
      if (obj.userData && obj.userData.disposeGeo && obj.geometry) obj.geometry.dispose();
    }
    this.capMeshes = [];
  }

  _rebuildStencilMeshes() {
    this._clearStencilCaps();
    if (!this.enableCutHatch) return;

    const planes = this.getActiveClippingPlanes();
    if (planes.length === 0) return;

    const size = new THREE.Vector3();
    this.modelBounds.getSize(size);
    const capSize = Math.max(size.x, size.y, size.z, 20) * 3.5;

    planes.forEach((plane, pIdx) => {
      const otherPlanes = planes.filter((_, i) => i !== pIdx);
      const baseOrder = 10 + pIdx * 4;

      const backMat = new THREE.MeshBasicMaterial({
        colorWrite: false, depthWrite: false, depthTest: false, side: THREE.BackSide,
        clippingPlanes: [plane], stencilWrite: true,
        stencilFunc: THREE.AlwaysStencilFunc,
        stencilFail: THREE.IncrementWrapStencilOp,
        stencilZFail: THREE.IncrementWrapStencilOp,
        stencilZPass: THREE.IncrementWrapStencilOp
      });

      const frontMat = new THREE.MeshBasicMaterial({
        colorWrite: false, depthWrite: false, depthTest: false, side: THREE.FrontSide,
        clippingPlanes: [plane], stencilWrite: true,
        stencilFunc: THREE.AlwaysStencilFunc,
        stencilFail: THREE.DecrementWrapStencilOp,
        stencilZFail: THREE.DecrementWrapStencilOp,
        stencilZPass: THREE.DecrementWrapStencilOp
      });

      this.modelGroups.forEach((entry) => {
        if (!entry.group.visible) return;
        entry.meshes.forEach((mesh) => {
          if (!mesh.visible) return;
          if (mesh.userData.origTransparent || mesh.userData.origOpacity < 0.85) return;

          mesh.updateWorldMatrix(true, false);

          const mBack = new THREE.Mesh(mesh.geometry, backMat);
          mBack.matrixAutoUpdate = false;
          mBack.matrix.copy(mesh.matrixWorld);
          mBack.renderOrder = baseOrder;
          this.stencilGroup.add(mBack);

          const mFront = new THREE.Mesh(mesh.geometry, frontMat);
          mFront.matrixAutoUpdate = false;
          mFront.matrix.copy(mesh.matrixWorld);
          mFront.renderOrder = baseOrder + 1;
          this.stencilGroup.add(mFront);
        });
      });

      const capGeo = new THREE.PlaneGeometry(capSize, capSize);
      const capMat = new THREE.MeshBasicMaterial({
        map: this.hatchTexture,
        color: 0xffffff,
        side: THREE.DoubleSide,
        clippingPlanes: otherPlanes,
        depthTest: true,
        depthWrite: true,
        polygonOffset: true,
        polygonOffsetFactor: -1,
        polygonOffsetUnits: -1,
        stencilWrite: true,
        stencilRef: 0,
        stencilFunc: THREE.NotEqualStencilFunc,
        stencilFail: THREE.ReplaceStencilOp,
        stencilZFail: THREE.ReplaceStencilOp,
        stencilZPass: THREE.ReplaceStencilOp
      });

      const capMesh = new THREE.Mesh(capGeo, capMat);
      capMesh.userData.disposeGeo = true;
      capMesh.userData.boundPlane = plane;
      capMesh.renderOrder = baseOrder + 2;
      this.stencilGroup.add(capMesh);
      this.capMeshes.push(capMesh);

      // Limpieza garantizada del stencil buffer para evitar fugas entre los 6 planos del Section Box
      if (otherPlanes.length > 0) {
        const clearMat = new THREE.MeshBasicMaterial({
          colorWrite: false,
          depthWrite: false,
          depthTest: false,
          side: THREE.DoubleSide,
          stencilWrite: true,
          stencilRef: 0,
          stencilFunc: THREE.AlwaysStencilFunc,
          stencilFail: THREE.ReplaceStencilOp,
          stencilZFail: THREE.ReplaceStencilOp,
          stencilZPass: THREE.ReplaceStencilOp
        });
        const clearMesh = new THREE.Mesh(capGeo, clearMat);
        clearMesh.userData.boundPlane = plane;
        clearMesh.renderOrder = baseOrder + 3;
        this.stencilGroup.add(clearMesh);
        this.capMeshes.push(clearMesh);
      }
    });

    this._updateCapMeshTransforms();
  }

  _updateCapMeshTransforms() {
    const center = new THREE.Vector3();
    if (!this.modelBounds.isEmpty()) this.modelBounds.getCenter(center);

    this.capMeshes.forEach((cap) => {
      const plane = cap.userData.boundPlane;
      if (!plane) return;
      const coplanarPt = new THREE.Vector3();
      plane.projectPoint(center, coplanarPt);
      cap.position.copy(coplanarPt);
      cap.lookAt(coplanarPt.clone().add(plane.normal));
    });
  }

  _clearCutBorder() {
    if (this.cutBorderLine) {
      this.cutBorderGroup.remove(this.cutBorderLine);
      this.cutBorderLine.geometry.dispose();
      this.cutBorderLine.material.dispose();
      this.cutBorderLine = null;
    }
  }

  _scheduleCutBorderRebuild() {
    if (this.cutBorderPendingTimer) clearTimeout(this.cutBorderPendingTimer);
    this.cutBorderPendingTimer = setTimeout(() => this._rebuildCutBorderImmediate(), 90);
  }

  _rebuildCutBorderImmediate() {
    this._clearCutBorder();
    if (!this.enableCutBorder) return;

    const planes = this.getActiveClippingPlanes();
    if (planes.length === 0) return;

    const positions = [];
    const vA = new THREE.Vector3(), vB = new THREE.Vector3(), vC = new THREE.Vector3();
    const p1 = new THREE.Vector3(), p2 = new THREE.Vector3();
    const maxSegments = 85000;

    const intersectEdge = (u, v, du, dv, out) => out.copy(u).lerp(v, du / (du - dv));

    const clipSegmentByPlanes = (a, b, otherPlanes) => {
      let t0 = 0, t1 = 1;
      const dx = b.x - a.x, dy = b.y - a.y, dz = b.z - a.z;
      for (let i = 0; i < otherPlanes.length; i++) {
        const pl = otherPlanes[i];
        const da = pl.distanceToPoint(a) + 0.002;
        const db = pl.distanceToPoint(b) + 0.002;
        if (da < 0 && db < 0) return false;
        if (da < 0 || db < 0) {
          const denom = da - db;
          if (Math.abs(denom) < 1e-8) continue;
          const t = da / denom;
          if (da < 0) t0 = Math.max(t0, t);
          else t1 = Math.min(t1, t);
          if (t0 > t1) return false;
        }
      }
      const ax = a.x + dx * t0, ay = a.y + dy * t0, az = a.z + dz * t0;
      const bx = a.x + dx * t1, by = a.y + dy * t1, bz = a.z + dz * t1;
      a.set(ax, ay, az);
      b.set(bx, by, bz);
      return true;
    };

    for (let pIdx = 0; pIdx < planes.length; pIdx++) {
      const plane = planes[pIdx];
      const otherPlanes = planes.filter((_, idx) => idx !== pIdx);
      const bias = plane.normal.clone().multiplyScalar(0.004);

      this.modelGroups.forEach((entry) => {
        if (!entry.group.visible) return;
        for (let mIdx = 0; mIdx < entry.meshes.length; mIdx++) {
          const mesh = entry.meshes[mIdx];
          if (!mesh.visible || !mesh.geometry.index) continue;
          if (mesh.userData.origTransparent || mesh.userData.origOpacity < 0.85) continue;

          mesh.updateWorldMatrix(true, false);
          const matWorld = mesh.matrixWorld;
          const posAttr = mesh.geometry.attributes.position;
          const idxArr = mesh.geometry.index.array;

          for (let i = 0; i < idxArr.length; i += 3) {
            if (positions.length / 6 >= maxSegments) break;

            vA.fromBufferAttribute(posAttr, idxArr[i]).applyMatrix4(matWorld);
            vB.fromBufferAttribute(posAttr, idxArr[i + 1]).applyMatrix4(matWorld);
            vC.fromBufferAttribute(posAttr, idxArr[i + 2]).applyMatrix4(matWorld);

            const dA = plane.distanceToPoint(vA);
            const dB = plane.distanceToPoint(vB);
            const dC = plane.distanceToPoint(vC);

            if ((dA > 0 && dB > 0 && dC > 0) || (dA < 0 && dB < 0 && dC < 0)) continue;

            const hits = [];
            if ((dA >= 0 && dB < 0) || (dA < 0 && dB >= 0)) { intersectEdge(vA, vB, dA, dB, p1); hits.push(p1.clone()); }
            if ((dB >= 0 && dC < 0) || (dB < 0 && dC >= 0)) { intersectEdge(vB, vC, dB, dC, p2); hits.push(p2.clone()); }
            if ((dC >= 0 && dA < 0) || (dC < 0 && dA >= 0)) {
              const p3 = new THREE.Vector3();
              intersectEdge(vC, vA, dC, dA, p3);
              hits.push(p3);
            }

            if (hits.length >= 2) {
              const segA = hits[0], segB = hits[1];
              if (segA.distanceToSquared(segB) < 1e-7) continue;
              if (otherPlanes.length === 0 || clipSegmentByPlanes(segA, segB, otherPlanes)) {
                positions.push(
                  segA.x + bias.x, segA.y + bias.y, segA.z + bias.z,
                  segB.x + bias.x, segB.y + bias.y, segB.z + bias.z
                );
              }
            }
          }
        }
      });
    }

    if (positions.length >= 6) {
      const lineGeo = new LineSegmentsGeometry();
      lineGeo.setPositions(positions);
      const lineMat = new LineMaterial({
        color: 0x0d1114,
        linewidth: 3.0,
        resolution: new THREE.Vector2(this.wrap.clientWidth || 1200, this.wrap.clientHeight || 800),
        dashed: false
      });
      this.cutBorderLine = new LineSegments2(lineGeo, lineMat);
      this.cutBorderLine.renderOrder = 60;
      this.cutBorderGroup.add(this.cutBorderLine);
    }
  }

  // ================= ELEMENT SELECTION (SHIFT + CLICK) & ISOLATION =================
  _findElemIdxInMesh(mesh, faceIndex) {
    const ranges = mesh.userData.elemRanges;
    if (!ranges || ranges.length < 3) return -1;
    let lo = 0, hi = Math.floor(ranges.length / 3) - 1;
    while (lo <= hi) {
      const mid = (lo + hi) >> 1;
      const start = ranges[mid * 3];
      const count = ranges[mid * 3 + 1];
      if (faceIndex < start) hi = mid - 1;
      else if (faceIndex >= start + count) lo = mid + 1;
      else return ranges[mid * 3 + 2];
    }
    return -1;
  }

  _pickVisibleSurface(clientX, clientY) {
    const rect = this.canvas.getBoundingClientRect();
    const ndc = new THREE.Vector2(
      ((clientX - rect.left) / rect.width) * 2 - 1,
      -((clientY - rect.top) / rect.height) * 2 + 1
    );
    const raycaster = new THREE.Raycaster();
    raycaster.setFromCamera(ndc, this.camera);

    const targets = [];
    this.modelGroups.forEach((entry) => {
      if (!entry.group.visible) return;
      entry.meshes.forEach((m) => { if (m.visible) targets.push(m); });
    });

    const hits = raycaster.intersectObjects(targets, false);
    const activePlanes = this.getActiveClippingPlanes();

    for (let i = 0; i < hits.length; i++) {
      const h = hits[i];
      let clipped = false;
      for (let p = 0; p < activePlanes.length; p++) {
        if (activePlanes[p].distanceToPoint(h.point) < -0.005) { clipped = true; break; }
      }
      if (!clipped) return h;
    }
    return null;
  }

  handleSelectionClick(clientX, clientY, isMulti) {
    const hit = this._pickVisibleSurface(clientX, clientY);
    if (!hit) {
      if (!isMulti) this.clearSelection();
      return;
    }

    const mesh = hit.object;
    const modelId = mesh.userData.modelId;
    const entry = this.modelGroups.get(modelId);
    if (!entry) return;

    let key, item;
    if (entry.isV2 && typeof hit.faceIndex === 'number') {
      const elemIdx = this._resolveElemIdxFromHit(mesh, hit.faceIndex);
      if (elemIdx >= 0 && entry.elementsMeta[elemIdx]) {
        key = `${modelId}::${elemIdx}`;
        item = { modelId, elemIdx, meta: entry.elementsMeta[elemIdx], isV2: true };
      }
    }

    if (!item) {
      key = `${modelId}::mesh_${mesh.uuid}`;
      item = {
        modelId, elemIdx: -1, mesh, isV2: false,
        meta: {
          id: mesh.name, uid: '',
          name: (mesh.name || 'Elemento').replace(/^Mesh_/, '').replace(/_/g, ' '),
          cat: mesh.userData.catGroup || 'Modelo 3D',
          fam: entry.name,
          type: mesh.userData.materialName || '-',
          lvl: mesh.userData.levelName || 'Nivel General'
        }
      };
    }

    if (!isMulti) {
      this.selectedKeys.clear();
      this.selectedItems.clear();
      this.selectedKeys.add(key);
      this.selectedItems.set(key, item);
    } else {
      if (this.selectedKeys.has(key)) {
        this.selectedKeys.delete(key);
        this.selectedItems.delete(key);
      } else {
        this.selectedKeys.add(key);
        this.selectedItems.set(key, item);
      }
    }

    this._rebuildSelectionOverlay();
    if (this.cb.onSelectionChanged) this.cb.onSelectionChanged(Array.from(this.selectedItems.values()));
  }

  _resolveElemIdxFromHit(mesh, faceIndex) {
    if (mesh.userData.activeTriElemMap && faceIndex < mesh.userData.activeTriElemMap.length) {
      return mesh.userData.activeTriElemMap[faceIndex];
    }
    return this._findElemIdxInMesh(mesh, faceIndex);
  }

  clearSelection() {
    this.selectedKeys.clear();
    this.selectedItems.clear();
    this._clearSelectionOverlay();
    if (this.cb.onSelectionChanged) this.cb.onSelectionChanged([]);
  }

  _clearSelectionOverlay() {
    while (this.selectionOverlayGroup.children.length > 0) {
      const c = this.selectionOverlayGroup.children[0];
      this.selectionOverlayGroup.remove(c);
      if (c.geometry) c.geometry.dispose();
      if (c.material) c.material.dispose();
    }
  }

  _rebuildSelectionOverlay() {
    this._clearSelectionOverlay();
    if (this.selectedItems.size === 0) return;

    const activePlanes = this.getActiveClippingPlanes();
    const highlightMat = new THREE.MeshBasicMaterial({
      color: this.brandColorHex,
      transparent: true,
      opacity: 0.42,
      side: THREE.DoubleSide,
      depthTest: true,
      polygonOffset: true,
      polygonOffsetFactor: -2,
      polygonOffsetUnits: -2,
      clippingPlanes: activePlanes
    });

    const byModel = new Map();
    this.selectedItems.forEach((item) => {
      if (item.isV2) {
        if (!byModel.has(item.modelId)) byModel.set(item.modelId, new Set());
        byModel.get(item.modelId).add(item.elemIdx);
      } else if (item.mesh) {
        const clone = new THREE.Mesh(item.mesh.geometry, highlightMat.clone());
        item.mesh.updateWorldMatrix(true, false);
        clone.matrixAutoUpdate = false;
        clone.matrix.copy(item.mesh.matrixWorld);
        this.selectionOverlayGroup.add(clone);
      }
    });

    byModel.forEach((elemSet, modelId) => {
      const entry = this.modelGroups.get(modelId);
      if (!entry) return;
      entry.meshes.forEach((mesh) => {
        const ranges = mesh.userData.elemRanges;
        if (!ranges || ranges.length < 3) return;
        const origIdx = mesh.userData.originalIndexArray;
        const posAttr = mesh.geometry.attributes.position;

        const selIndices = [];
        for (let r = 0; r < ranges.length; r += 3) {
          if (!elemSet.has(ranges[r + 2])) continue;
          const start = ranges[r] * 3;
          const end = (ranges[r] + ranges[r + 1]) * 3;
          for (let k = start; k < end; k++) selIndices.push(origIdx[k]);
        }

        if (selIndices.length > 0) {
          const geo = new THREE.BufferGeometry();
          geo.setAttribute('position', posAttr);
          geo.setIndex(selIndices);
          const m = new THREE.Mesh(geo, highlightMat.clone());
          mesh.updateWorldMatrix(true, false);
          m.matrixAutoUpdate = false;
          m.matrix.copy(mesh.matrixWorld);
          this.selectionOverlayGroup.add(m);
        }
      });
    });
  }

  getSelectionBoundingBox() {
    if (this.selectionOverlayGroup.children.length === 0) return null;
    const box = new THREE.Box3();
    this.selectionOverlayGroup.children.forEach((m) => {
      m.geometry.computeBoundingBox();
      if (m.geometry.boundingBox) {
        box.union(m.geometry.boundingBox.clone().applyMatrix4(m.matrix));
      }
    });
    return box;
  }

  isolateSelection() {
    if (this.selectedItems.size === 0) return;
    this.isolatedMode = true;
    this._applyElementVisibilityFilters();
    const box = this.getSelectionBoundingBox();
    if (box && !box.isEmpty()) this.fitCameraToBox(box, true);
  }

  hideSelection() {
    if (this.selectedItems.size === 0) return;
    this.selectedKeys.forEach((k) => this.hiddenKeys.add(k));
    this.clearSelection();
    this._applyElementVisibilityFilters();
  }

  showAllElements() {
    this.isolatedMode = false;
    this.hiddenKeys.clear();
    this.showAllLevels();
    this._applyElementVisibilityFilters();
  }

  zoomToSelection() {
    const box = this.getSelectionBoundingBox();
    if (box && !box.isEmpty()) this.fitCameraToBox(box, true);
  }

  _applyElementVisibilityFilters() {
    this.modelGroups.forEach((entry) => {
      const modelId = entry.id;
      entry.meshes.forEach((mesh) => {
        if (!entry.isV2) {
          const k = `${modelId}::mesh_${mesh.uuid}`;
          mesh.visible = this.isolatedMode ? this.selectedKeys.has(k) : !this.hiddenKeys.has(k);
          return;
        }

        const ranges = mesh.userData.elemRanges;
        const origIdx = mesh.userData.originalIndexArray;
        if (!ranges || !origIdx) return;

        if (!this.isolatedMode && this.hiddenKeys.size === 0) {
          mesh.geometry.setIndex(new THREE.BufferAttribute(origIdx, 1));
          mesh.userData.activeTriElemMap = null;
          return;
        }

        const filteredIdx = [];
        const triElemMap = [];
        for (let r = 0; r < ranges.length; r += 3) {
          const elemIdx = ranges[r + 2];
          const k = `${modelId}::${elemIdx}`;
          const keep = this.isolatedMode ? this.selectedKeys.has(k) : !this.hiddenKeys.has(k);
          if (!keep) continue;

          const startTri = ranges[r];
          const triCount = ranges[r + 1];
          for (let t = 0; t < triCount; t++) {
            const base = (startTri + t) * 3;
            filteredIdx.push(origIdx[base], origIdx[base + 1], origIdx[base + 2]);
            triElemMap.push(elemIdx);
          }
        }

        mesh.geometry.setIndex(new THREE.BufferAttribute(new Uint32Array(filteredIdx), 1));
        mesh.userData.activeTriElemMap = triElemMap;
      });
    });

    this._rebuildStencilMeshes();
    this._scheduleCutBorderRebuild();
  }

  // ================= ACTIVE TOOL & MEASUREMENTS =================
  setActiveTool(tool) {
    this.activeTool = tool;
    this._syncControlMouseButtons();
    if (tool !== 'measure') this.snapMarker.visible = false;

    const cursors = {
      select: 'default',
      orbit: 'grab',
      pan: 'move',
      zoom: 'ns-resize',
      measure: 'crosshair',
      issuePin: 'crosshair'
    };
    this.canvas.style.cursor = cursors[tool] || 'default';
  }

  clearActiveMeasurement() {
    this.measurePoints = [];
    while (this.measureGroup.children.length > 0) {
      const c = this.measureGroup.children[0];
      this.measureGroup.remove(c);
      if (c.geometry) c.geometry.dispose();
      if (c.material) c.material.dispose();
    }
    if (this.activeMeasureLabelEl) {
      this.activeMeasureLabelEl.remove();
      this.activeMeasureLabelEl = null;
    }
  }

  _snapPointOnHit(hit) {
    const pt = hit.point.clone();
    if (hit.face && hit.object && hit.object.geometry) {
      const pos = hit.object.geometry.attributes.position;
      const mat = hit.object.matrixWorld;
      const verts = [hit.face.a, hit.face.b, hit.face.c];
      let bestDist = 0.18;
      let bestPt = null;
      const tmp = new THREE.Vector3();
      verts.forEach((vi) => {
        tmp.fromBufferAttribute(pos, vi).applyMatrix4(mat);
        const d = tmp.distanceTo(pt);
        if (d < bestDist) { bestDist = d; bestPt = tmp.clone(); }
      });
      if (bestPt) return bestPt;
    }
    return pt;
  }

  handleMeasureClick(clientX, clientY) {
    const hit = this._pickVisibleSurface(clientX, clientY);
    if (!hit) return;

    const pt = this._snapPointOnHit(hit);
    if (this.measurePoints.length >= 2) this.clearActiveMeasurement();

    this.measurePoints.push(pt);
    this._drawMeasurementPoints(this.measurePoints);

    if (this.measurePoints.length === 2 && this.cb.onMeasurementCompleted) {
      const p1 = this.measurePoints[0], p2 = this.measurePoints[1];
      this.cb.onMeasurementCompleted({
        pointA: [p1.x, p1.y, p1.z],
        pointB: [p2.x, p2.y, p2.z],
        distanceMeters: p1.distanceTo(p2),
        dx: Math.abs(p2.x - p1.x),
        dy: Math.abs(p2.z - p1.z),
        dz: Math.abs(p2.y - p1.y)
      });
    }
  }

  showSavedMeasurementIn3D(m, formattedLabel) {
    this.clearActiveMeasurement();
    const p1 = new THREE.Vector3(...m.pointA);
    const p2 = new THREE.Vector3(...m.pointB);
    this.measurePoints = [p1, p2];
    this._drawMeasurementPoints(this.measurePoints, formattedLabel);
    if (m.camera) this.restoreViewpoint(m.camera, true);
  }

  updateActiveMeasureLabel(text) {
    if (this.activeMeasureLabelEl) this.activeMeasureLabelEl.textContent = text;
  }

  _drawMeasurementPoints(pts, labelText = '') {
    while (this.measureGroup.children.length > 0) {
      const c = this.measureGroup.children[0];
      this.measureGroup.remove(c);
      if (c.geometry) c.geometry.dispose();
      if (c.material) c.material.dispose();
    }
    if (this.activeMeasureLabelEl) {
      this.activeMeasureLabelEl.remove();
      this.activeMeasureLabelEl = null;
    }

    const dotMat = new THREE.MeshBasicMaterial({ color: 0xd97706, depthTest: false });
    pts.forEach((p) => {
      const dot = new THREE.Mesh(new THREE.SphereGeometry(0.11, 14, 14), dotMat.clone());
      dot.position.copy(p);
      dot.renderOrder = 998;
      this.measureGroup.add(dot);
    });

    if (pts.length === 2) {
      const lineGeo = new LineSegmentsGeometry();
      lineGeo.setPositions([pts[0].x, pts[0].y, pts[0].z, pts[1].x, pts[1].y, pts[1].z]);
      const lineMat = new LineMaterial({
        color: 0xd97706,
        linewidth: 3,
        resolution: new THREE.Vector2(this.wrap.clientWidth || 1200, this.wrap.clientHeight || 800),
        depthTest: false
      });
      const line = new LineSegments2(lineGeo, lineMat);
      line.renderOrder = 997;
      this.measureGroup.add(line);

      const el = document.createElement('div');
      el.className = 'measure-label-3d';
      el.textContent = labelText || `${pts[0].distanceTo(pts[1]).toFixed(2)} m`;
      this.overlayLayer.appendChild(el);
      this.activeMeasureLabelEl = el;
    }
  }

  // ================= ACC ISSUE PINS & VIEWPOINTS =================
  handleIssuePinClick(clientX, clientY) {
    const hit = this._pickVisibleSurface(clientX, clientY);
    if (!hit) return;

    const pt = hit.point.clone();
    const norm = hit.face ? hit.face.normal.clone().transformDirection(hit.object.matrixWorld).normalize() : new THREE.Vector3(0, 1, 0);

    let linkedModelId = hit.object.userData.modelId || '';
    let linkedElementId = '', linkedElementGuid = '', linkedElementName = '';
    let detectedLocation = hit.object.userData.levelName || '';

    const entry = this.modelGroups.get(linkedModelId);
    if (entry && entry.isV2 && typeof hit.faceIndex === 'number') {
      const elemIdx = this._resolveElemIdxFromHit(hit.object, hit.faceIndex);
      if (elemIdx >= 0 && entry.elementsMeta[elemIdx]) {
        const em = entry.elementsMeta[elemIdx];
        linkedElementId = em.id || '';
        linkedElementGuid = em.uid || '';
        linkedElementName = `${em.cat}: ${em.fam ? em.fam + ' - ' : ''}${em.name}`;
        detectedLocation = em.lvl || detectedLocation;
      }
    }

    const viewpoint = this.captureViewpoint();
    const snapshotBase64 = this.captureSnapshotDataUrl();

    if (this.cb.onIssuePinPlaced) {
      this.cb.onIssuePinPlaced({
        pinPosition: [pt.x, pt.y, pt.z],
        pinNormal: [norm.x, norm.y, norm.z],
        linkedModelId, linkedElementId, linkedElementGuid, linkedElementName,
        detectedLocation, viewpoint, snapshotBase64
      });
    }
  }

  setIssuesForPins(issues) {
    this.issuesData = issues || [];
    this.pinElements.forEach(({ el }) => {
      if (el && el.remove) el.remove();
    });
    this.pinElements.clear();

    this.issuesData.forEach((iss) => {
      if (!iss.pinPosition || iss.pinPosition.length !== 3) return;
      const el = document.createElement('div');
      el.className = 'issue-pin-3d';
      const statusKey = (iss.status || 'Open').replace(/\s+/g, '');
      el.innerHTML = `<div class="pin-bubble pin-status-${statusKey}">#${iss.number}</div><div class="pin-stem"></div>`;
      el.title = `#${iss.number} · ${iss.title} (${iss.status})`;
      el.addEventListener('click', (e) => {
        e.stopPropagation();
        if (this.cb.onIssuePinClicked) this.cb.onIssuePinClicked(iss);
      });
      this.overlayLayer.appendChild(el);
      this.pinElements.set(iss.id, { el, pos: new THREE.Vector3(...iss.pinPosition) });
    });
  }

  setPinsVisible(visible) {
    this.showPins = visible;
    this.pinElements.forEach(({ el }) => { if (!visible) el.style.display = 'none'; });
  }

  captureViewpoint() {
    const pos = this.camera.position, tgt = this.controls.target, up = this.camera.up;
    let clipping = { mode: 'none' };
    if (this.clipMode === 'plane') {
      clipping = {
        mode: 'plane',
        planeNormal: [this.gumballPlane.normal.x, this.gumballPlane.normal.y, this.gumballPlane.normal.z],
        planeConstant: this.gumballPlane.constant,
        planeOrigin: [this.gumballAnchor.position.x, this.gumballAnchor.position.y, this.gumballAnchor.position.z]
      };
    } else if (this.clipMode === 'box') {
      clipping = {
        mode: 'box',
        boxMin: [this.sectionBoxBounds.min.x, this.sectionBoxBounds.min.y, this.sectionBoxBounds.min.z],
        boxMax: [this.sectionBoxBounds.max.x, this.sectionBoxBounds.max.y, this.sectionBoxBounds.max.z]
      };
    }
    const allLevelsOn = this.allLevels.length === 0 || this.enabledLevels.size === this.allLevels.length;
    const enabledLevels = allLevelsOn ? null : Array.from(this.enabledLevels);
    const orthoHeight = (this.orthoCamera.top - this.orthoCamera.bottom) / Math.max(this.orthoCamera.zoom, 0.01);
    return {
      position: [pos.x, pos.y, pos.z],
      target: [tgt.x, tgt.y, tgt.z],
      up: [up.x, up.y, up.z],
      projection: this.projectionMode,
      fieldOfView: this.perspCamera.fov,
      orthoHeight,
      clipping,
      enabledLevels,
      hideTopLevelCeilings: this.hideTopLevelCeilings,
      autoCutUpperLevel: this.autoCutUpperLevel
    };
  }

  restoreViewpoint(vp, animate = true) {
    if (!vp || !vp.position || !vp.target) return;
    if (vp.projection && vp.projection !== this.projectionMode) this.setProjectionMode(vp.projection);

    // 1. Restaurar estado de niveles (o restaurar todos si la vista no tenía filtro de niveles)
    if (this.allLevels.length > 0) {
      if (Array.isArray(vp.enabledLevels) && vp.enabledLevels.length > 0) {
        if (typeof vp.hideTopLevelCeilings === 'boolean') this.hideTopLevelCeilings = vp.hideTopLevelCeilings;
        if (typeof vp.autoCutUpperLevel === 'boolean') this.autoCutUpperLevel = vp.autoCutUpperLevel;
        this.enabledLevels = new Set(vp.enabledLevels);
        this._applyLevelFiltering();
      } else if (this.enabledLevels.size !== this.allLevels.length) {
        this.showAllLevels();
      }
    }

    // 2. Restaurar estado de planos de corte / Section Box
    if (vp.clipping) {
      if (vp.clipping.mode === 'plane' && vp.clipping.planeNormal && vp.clipping.planeOrigin) {
        this.gumballAnchor.position.set(...vp.clipping.planeOrigin);
        const n = new THREE.Vector3(...vp.clipping.planeNormal).normalize();
        this.gumballAnchor.quaternion.setFromUnitVectors(new THREE.Vector3(0, 0, 1), n);
        this.setClipMode('plane');
        this._syncGumballToPlane();
      } else if (vp.clipping.mode === 'box' && vp.clipping.boxMin && vp.clipping.boxMax) {
        this.sectionBoxBounds.min.set(...vp.clipping.boxMin);
        this.sectionBoxBounds.max.set(...vp.clipping.boxMax);
        this.setClipMode('box');
        this._syncSectionBoxPlanesAndVisuals();
        if (this.cb.onSectionBoxChanged) this.cb.onSectionBoxChanged(this.sectionBoxBounds);
      } else if (vp.clipping.mode === 'none' && this.clipMode !== 'none') {
        this.setClipMode('none');
      }
    }

    const p = new THREE.Vector3(...vp.position);
    const t = new THREE.Vector3(...vp.target);
    if (animate) this.animateCameraTo(p, t, 480);
    else {
      this.camera.position.copy(p);
      this.controls.target.copy(t);
      this.controls.update();
    }

    if (this.cb.onViewpointRestored) this.cb.onViewpointRestored(vp);
  }

  fitSectionBoxAroundPoint(pointArr, halfSize = 3.5) {
    if (!Array.isArray(pointArr) || pointArr.length < 3) return false;
    const [x, y, z] = pointArr;
    const minV = new THREE.Vector3(x - halfSize, y - 1.8, z - halfSize);
    const maxV = new THREE.Vector3(x + halfSize, y + 2.6, z + halfSize);
    if (!this.modelBounds.isEmpty()) {
      minV.max(this.modelBounds.min.clone().addScalar(-0.5));
      maxV.min(this.modelBounds.max.clone().addScalar(0.5));
    }
    this.setSectionBoxBounds(minV, maxV);
    this.setClipMode('box');
    if (this.cb.onSectionBoxChanged) this.cb.onSectionBoxChanged(this.sectionBoxBounds);
    this.fitCameraToBox(this.sectionBoxBounds, true);
    return true;
  }

  captureSnapshotDataUrl() {
    // Temporarily paint warm studio background for crisp PNG snapshots (for ACC & BCF)
    const prevBg = this.scene.background;
    this.scene.background = new THREE.Color(0xefefe9);
    this.renderer.render(this.scene, this.camera);
    let url = '';
    try { url = this.canvas.toDataURL('image/png', 0.88); } catch {}
    this.scene.background = prevBg;
    this.renderer.render(this.scene, this.camera);
    return url;
  }

  // ================= POINTER EVENTS (REVIT NAVIGATION + SLEEK GRIP DRAG) =================
  _raycastSectionBoxGrip(clientX, clientY) {
    if (this.clipMode !== 'box') return null;
    const rect = this.canvas.getBoundingClientRect();
    const ndc = new THREE.Vector2(
      ((clientX - rect.left) / rect.width) * 2 - 1,
      -((clientY - rect.top) / rect.height) * 2 + 1
    );
    const rc = new THREE.Raycaster();
    rc.setFromCamera(ndc, this.camera);
    const hitMeshes = this.sectionBoxHandles.map((g) => g.userData.hitMesh);
    const hits = rc.intersectObjects(hitMeshes, false);
    if (hits.length === 0) return null;
    return { grip: hits[0].object.userData.parentGrip, point: hits[0].point };
  }

  _setHoveredGrip(grip) {
    if (this.hoveredHandle === grip) return;
    if (this.hoveredHandle && this.hoveredHandle !== this.draggingHandle) {
      this.hoveredHandle.userData.bodyMat.color.copy(this.hoveredHandle.userData.baseColor);
    }
    this.hoveredHandle = grip;
    if (grip) {
      grip.userData.bodyMat.color.setHex(0x15181a);
      this.canvas.style.cursor = 'grab';
      this._updateActiveFaceHighlight(grip);
    } else if (!this.draggingHandle) {
      this.setActiveTool(this.activeTool);
      this._updateActiveFaceHighlight(null);
    }
    this._syncSectionBoxPlanesAndVisuals();
  }

  _bindEvents() {
    this.canvas.addEventListener('contextmenu', (e) => e.preventDefault());

    // Capture phase listener for authentic Revit Middle-Button (Middle = Pan, Shift + Middle = Orbit!)
    this.canvas.addEventListener('pointerdown', (e) => {
      if (e.button === 1) {
        this.controls.mouseButtons.MIDDLE = e.shiftKey ? THREE.MOUSE.ROTATE : THREE.MOUSE.PAN;
      }
    }, true);

    this.canvas.addEventListener('pointerdown', (e) => {
      this.pointerDownPos = { x: e.clientX, y: e.clientY };

      // Dynamic Zoom tool (Left-drag when Z mode is active)
      if (e.button === 0 && this.activeTool === 'zoom') {
        this.dynZoom.active = true;
        this.dynZoom.lastY = e.clientY;
        this.controls.enabled = false;
        return;
      }

      // Left-click Section Box Grip drag
      if (e.button === 0 && this.clipMode === 'box') {
        const res = this._raycastSectionBoxGrip(e.clientX, e.clientY);
        if (res) {
          this.draggingHandle = res.grip;
          const info = res.grip.userData.sboxHandle;
          const camDir = new THREE.Vector3();
          this.camera.getWorldDirection(camDir);
          const side = new THREE.Vector3().crossVectors(info.dir, camDir);
          const planeNormal = new THREE.Vector3().crossVectors(side, info.dir).normalize();
          if (planeNormal.lengthSq() < 0.01) planeNormal.copy(camDir).negate();
          this.dragPlane.setFromNormalAndCoplanarPoint(planeNormal, res.point);
          this.dragStartHit.copy(res.point);
          this.dragStartVal = info.key.startsWith('max')
            ? this.sectionBoxBounds.max[info.axis]
            : this.sectionBoxBounds.min[info.axis];
          this.controls.enabled = false;
          this.canvas.style.cursor = 'grabbing';
          this._updateActiveFaceHighlight(res.grip);
          this.canvas.setPointerCapture(e.pointerId);
          return;
        }
      }
    });

    this.canvas.addEventListener('pointermove', (e) => {
      // Dynamic Zoom mode
      if (this.dynZoom.active) {
        const dy = e.clientY - this.dynZoom.lastY;
        this.dynZoom.lastY = e.clientY;
        const factor = Math.pow(1.008, dy);
        if (this.projectionMode === 'perspective') {
          const offset = this.camera.position.clone().sub(this.controls.target).multiplyScalar(factor);
          if (offset.length() > 0.3 && offset.length() < 1500) {
            this.camera.position.copy(this.controls.target).add(offset);
          }
        } else {
          this.orthoCamera.zoom = THREE.MathUtils.clamp(this.orthoCamera.zoom / factor, 0.05, 50);
          this.orthoCamera.updateProjectionMatrix();
        }
        return;
      }

      // Dragging Section Box Grip
      if (this.draggingHandle) {
        const rect = this.canvas.getBoundingClientRect();
        const ndc = new THREE.Vector2(
          ((e.clientX - rect.left) / rect.width) * 2 - 1,
          -((e.clientY - rect.top) / rect.height) * 2 + 1
        );
        const rc = new THREE.Raycaster();
        rc.setFromCamera(ndc, this.camera);
        const curHit = new THREE.Vector3();
        if (rc.ray.intersectPlane(this.dragPlane, curHit)) {
          const info = this.draggingHandle.userData.sboxHandle;
          const delta = curHit[info.axis] - this.dragStartHit[info.axis];
          const newVal = this.dragStartVal + delta;
          const newMin = this.sectionBoxBounds.min.clone();
          const newMax = this.sectionBoxBounds.max.clone();
          if (info.key.startsWith('max')) newMax[info.axis] = newVal;
          else newMin[info.axis] = newVal;
          this.setSectionBoxBounds(newMin, newMax);
          if (this.cb.onSectionBoxChanged) this.cb.onSectionBoxChanged(this.sectionBoxBounds);
        }
        return;
      }

      // Hover feedback on Section Box Grips
      if (this.clipMode === 'box') {
        const res = this._raycastSectionBoxGrip(e.clientX, e.clientY);
        this._setHoveredGrip(res ? res.grip : null);
      }

      // Snap indicator when measuring
      if (this.activeTool === 'measure') {
        const hit = this._pickVisibleSurface(e.clientX, e.clientY);
        if (hit) {
          this.snapMarker.position.copy(this._snapPointOnHit(hit));
          this.snapMarker.visible = true;
        } else {
          this.snapMarker.visible = false;
        }
      }
    });

    this.canvas.addEventListener('pointerup', (e) => {
      if (this.dynZoom.active) {
        this.dynZoom.active = false;
        this.controls.enabled = true;
        return;
      }

      if (this.draggingHandle) {
        this.draggingHandle = null;
        this.controls.enabled = true;
        try { this.canvas.releasePointerCapture(e.pointerId); } catch {}
        this._updateActiveFaceHighlight(this.hoveredHandle);
        this._rebuildCutBorderImmediate();
        return;
      }

      const moveDist = Math.hypot(e.clientX - this.pointerDownPos.x, e.clientY - this.pointerDownPos.y);
      if (e.button === 0 && moveDist < 6) {
        if (this.activeTool === 'measure') {
          this.handleMeasureClick(e.clientX, e.clientY);
        } else if (this.activeTool === 'issuePin') {
          this.handleIssuePinClick(e.clientX, e.clientY);
        } else if (this.activeTool === 'select') {
          this.handleSelectionClick(e.clientX, e.clientY, e.shiftKey || e.ctrlKey);
        }
      }
    });

    window.addEventListener('resize', () => this.onResize());
  }

  onResize() {
    const w = this.wrap.clientWidth || 800;
    const h = this.wrap.clientHeight || 600;
    const aspect = w / h;

    this.perspCamera.aspect = aspect;
    this.perspCamera.updateProjectionMatrix();

    const halfH = (this.orthoCamera.top - this.orthoCamera.bottom) / 2;
    this.orthoCamera.left = -halfH * aspect;
    this.orthoCamera.right = halfH * aspect;
    this.orthoCamera.updateProjectionMatrix();

    this.renderer.setSize(w, h);
    if (this.cutBorderLine && this.cutBorderLine.material) {
      this.cutBorderLine.material.resolution.set(w, h);
    }
  }

  _updateProjectedOverlays() {
    const w = this.wrap.clientWidth;
    const h = this.wrap.clientHeight;
    const tmp = new THREE.Vector3();

    if (this.showPins) {
      this.pinElements.forEach(({ el, pos }) => {
        tmp.copy(pos).project(this.camera);
        if (tmp.z > 1 || tmp.z < -1) el.style.display = 'none';
        else {
          el.style.display = 'flex';
          el.style.left = `${(tmp.x * 0.5 + 0.5) * w}px`;
          el.style.top = `${(-tmp.y * 0.5 + 0.5) * h}px`;
        }
      });
    }

    if (this.activeMeasureLabelEl && this.measurePoints.length === 2) {
      tmp.copy(this.measurePoints[0]).add(this.measurePoints[1]).multiplyScalar(0.5).project(this.camera);
      if (tmp.z > 1) this.activeMeasureLabelEl.style.display = 'none';
      else {
        this.activeMeasureLabelEl.style.display = 'block';
        this.activeMeasureLabelEl.style.left = `${(tmp.x * 0.5 + 0.5) * w}px`;
        this.activeMeasureLabelEl.style.top = `${(-tmp.y * 0.5 + 0.5) * h}px`;
      }
    }
  }

  _animate() {
    requestAnimationFrame(() => this._animate());

    if (this.camAnim) {
      const elapsed = performance.now() - this.camAnim.startTime;
      const t = Math.min(1, elapsed / this.camAnim.duration);
      const ease = 1 - Math.pow(1 - t, 3);
      this.camera.position.lerpVectors(this.camAnim.fromPos, this.camAnim.toPos, ease);
      this.controls.target.lerpVectors(this.camAnim.fromTarget, this.camAnim.toTarget, ease);
      if (t >= 1) this.camAnim = null;
    }

    this.controls.update();
    this.renderer.render(this.scene, this.camera);

    if (this.vcRenderer && this.vcCube) {
      this.vcCube.quaternion.copy(this.camera.quaternion).invert();
      this.vcRenderer.render(this.vcScene, this.vcCamera);
    }

    // Sync compass ring azimuth with camera
    if (this.compassEl) {
      const dir = new THREE.Vector3();
      this.camera.getWorldDirection(dir);
      const azDeg = THREE.MathUtils.radToDeg(Math.atan2(dir.x, -dir.z));
      this.compassEl.style.transform = `rotate(${azDeg.toFixed(1)}deg)`;
    }

    this._updateProjectedOverlays();
  }
}
