import urllib.request
import json

base_url = "http://localhost:5000"

req = urllib.request.urlopen(f"{base_url}/api/projects")
projects = json.loads(req.read().decode("utf-8"))

print(f"Total Proyectos: {len(projects)}")
for p in projects:
    pid = p["id"]
    pname = p["name"]
    print(f"\n==========================================")
    print(f"PROYECTO: {pname} (ID: {pid}, Codigo: {p.get('code')})")
    print(f"==========================================")
    
    m_req = urllib.request.urlopen(f"{base_url}/api/projects/{pid}/models")
    models = json.loads(m_req.read().decode("utf-8"))
    print(f"Total Modelos en este proyecto: {len(models)}")
    
    for m in models:
        mid = m["id"]
        mname = m["name"]
        cur_v = m["currentVersionNumber"]
        locked = m.get("isLocked")
        locked_by = m.get("lockedBy")
        print(f"\n  * MODELO: '{mname}'")
        print(f"    - ID: {mid}")
        print(f"    - Version Actual Registrada: V{cur_v}")
        print(f"    - Bloqueo Exclusivo (Lock): {locked} (LockedBy: '{locked_by}')")
        
        v_req = urllib.request.urlopen(f"{base_url}/api/models/{mid}/versions")
        versions = json.loads(v_req.read().decode("utf-8"))
        print(f"    - Historial de Versiones ({len(versions)} versiones):")
        for v in versions:
            print(f"       [V{v['versionNumber']}] - Creado por: '{v['createdBy']}' | Fecha: {v['createdAtUtc']} | Mensaje: \"{v['commitMessage']}\" | Tam: {v['fileSizeBytes']} bytes")
