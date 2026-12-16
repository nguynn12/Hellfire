using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using Hellfire.Dungeon;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

public static class TestMapAuditor
{
    private const string ScenePath = "Assets/_Project/Scenes/TestMap_phuoc.unity";
    private const string ReportPath = "c:/School/LTG/Hellfire/audit_testmap_report.txt";

    public static void SyncWallBrickMaterials()
    {
        Scene activeScene = SceneManager.GetActiveScene();
        if (activeScene.path != ScenePath)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            activeScene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        // 1. Find reference brick wall material from Stage_01_StartCorridor
        Material refBrickMat = null;
        GameObject stage1 = GameObject.Find("Stage_01_StartCorridor");
        if (stage1 != null)
        {
            foreach (MeshRenderer mr in stage1.GetComponentsInChildren<MeshRenderer>(true))
            {
                foreach (Material m in mr.sharedMaterials)
                {
                    if (m != null && !m.name.Contains("Floor") && !m.name.Contains("Roof"))
                    {
                        refBrickMat = m;
                        break;
                    }
                }
                if (refBrickMat != null) break;
            }
        }

        if (refBrickMat == null)
        {
            Debug.LogError("[TestMapAuditor] Could not find reference brick Material in Stage_01_StartCorridor.");
            return;
        }

        const string standardMatPath = "Assets/_Project/Art/Materials/CustomRooms/Mat_DungeonWall_Brick_Standard.mat";
        Material standardMat = AssetDatabase.LoadAssetAtPath<Material>(standardMatPath);
        if (standardMat == null)
        {
            standardMat = new Material(refBrickMat);
            AssetDatabase.CreateAsset(standardMat, standardMatPath);
            AssetDatabase.SaveAssets();
        }

        // Helper to apply material with scale-matched tiling
        int updatedPrefabs = 0;
        string[] prefabPaths = {
            "Assets/_Project/Prefabs/Map/CustomRooms/Room_Combat_Rect.prefab",
            "Assets/_Project/Prefabs/Map/CustomRooms/Room_Boss_Square.prefab",
            "Assets/_Project/Prefabs/Map/CustomRooms/Connector_Doorway_4m.prefab"
        };

        foreach (string pPath in prefabPaths)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(pPath);
            if (root == null) continue;
            try
            {
                int count = ApplyBrickMaterialToChildren(root, standardMat, pPath);
                if (count > 0)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, pPath);
                    updatedPrefabs++;
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // Also update scene objects (e.g., Doorway_Blocker or overrides)
        int updatedSceneObjs = 0;
        string[] targetRoots = { "Stage_02_CombatRoom_1", "Stage_04_CombatRoom_2", "Stage_06_BossArena", "Connector_01", "Connector_02", "Connector_03", "Connector_04", "Connector_05", "Doorway_Blocker" };
        foreach (string rName in targetRoots)
        {
            GameObject go = GameObject.Find(rName);
            if (go != null) updatedSceneObjs += ApplyBrickMaterialToChildren(go, standardMat, "Scene");
        }

        EditorSceneManager.MarkSceneDirty(activeScene);
        EditorSceneManager.SaveScene(activeScene);
        AssetDatabase.SaveAssets();
        Debug.Log($"[TestMapAuditor] Synced brick wall material '{standardMatPath}' across {updatedPrefabs} prefabs and {updatedSceneObjs} scene renderers.");
    }

    private static int ApplyBrickMaterialToChildren(GameObject root, Material baseMat, string context)
    {
        int count = 0;
        foreach (MeshRenderer mr in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            string n = mr.gameObject.name;
            if (n.IndexOf("Floor", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Roof", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Ceiling", StringComparison.OrdinalIgnoreCase) >= 0)
                continue;

            bool isWallOrPillar = n.IndexOf("Wall", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                  n.IndexOf("Pillar", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                  n.IndexOf("Column", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                  n.IndexOf("Lintel", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                  n.IndexOf("Blocker", StringComparison.OrdinalIgnoreCase) >= 0;
            if (!isWallOrPillar) continue;

            mr.sharedMaterial = baseMat;
            EditorUtility.SetDirty(mr);
            count++;
        }
        return count;
    }

    [MenuItem("Hellfire/Convert TestMap to Online")]
    public static void ConvertToOnline()
    {
        Scene activeScene = SceneManager.GetActiveScene();
        if (activeScene.path != ScenePath)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            activeScene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        GameObject playerOffline = GameObject.Find("Player_Offline");
        if (playerOffline != null && playerOffline.activeSelf)
        {
            playerOffline.SetActive(false);
            EditorUtility.SetDirty(playerOffline);
            Debug.Log("[TestMapAuditor] Disabled Player_Offline for Online mode.");
        }

        GameObject netMgr = GameObject.Find("NetworkManager");
        if (netMgr != null && !netMgr.activeSelf)
        {
            netMgr.SetActive(true);
            EditorUtility.SetDirty(netMgr);
            Debug.Log("[TestMapAuditor] Enabled NetworkManager.");
        }
        else if (netMgr == null)
        {
            Debug.LogWarning("[TestMapAuditor] NetworkManager not found in scene! Please add NetworkManager prefab to host/join.");
        }

        var triggers = UnityEngine.Object.FindObjectsByType<RoomEncounterTrigger>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var enemySet = new HashSet<GameObject>();
        foreach (var trig in triggers)
        {
            var list = GetPrivateField<List<GameObject>>(trig, "roomEnemies");
            if (list == null) continue;
            foreach (var e in list) if (e != null) enemySet.Add(e);
        }
        GameObject boss = GameObject.Find("Boss_HellfireLord");
        if (boss != null) enemySet.Add(boss);

        int updatedEnemies = 0;
        foreach (GameObject enemy in enemySet)
        {
            bool changed = false;
            var dummy = enemy.GetComponent<Hellfire.Combat.OfflineDummyHealth>();
            if (dummy != null)
            {
                UnityEngine.Object.DestroyImmediate(dummy, true);
                changed = true;
            }
            if (enemy.GetComponent<Unity.Netcode.NetworkObject>() == null)
            {
                enemy.AddComponent<Unity.Netcode.NetworkObject>();
                changed = true;
            }
            if (enemy.GetComponent<Hellfire.Combat.Health>() == null)
            {
                enemy.AddComponent<Hellfire.Combat.Health>();
                changed = true;
            }
            if (changed)
            {
                EditorUtility.SetDirty(enemy);
                updatedEnemies++;
            }
        }

        EditorSceneManager.MarkSceneDirty(activeScene);
        EditorSceneManager.SaveScene(activeScene);
        Debug.Log($"[TestMapAuditor] Converted TestMap_phuoc to Online mode ({updatedEnemies} enemies updated) and saved scene.");
    }

    [MenuItem("Hellfire/Fix TestMap Gates & Enemies")]
    public static void FixGatesAndEnemies()
    {
        Scene activeScene = SceneManager.GetActiveScene();
        if (activeScene.path != ScenePath)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            activeScene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        int fixedGates = 0;
        for (int i = 1; i <= 5; i++)
        {
            GameObject gateGo = GameObject.Find($"RoomGate_0{i}");
            if (gateGo == null) continue;
            foreach (Transform t in gateGo.GetComponentsInChildren<Transform>(true))
            {
                if (GameObjectUtility.GetStaticEditorFlags(t.gameObject) != 0)
                {
                    GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
                }
            }
            EditorUtility.SetDirty(gateGo);
            fixedGates++;
        }

        int fixedEnemies = 0;
        int vmLayer = LayerMask.NameToLayer("Viewmodel");
        int bodyLayer = LayerMask.NameToLayer("PlayerBody");
        int enemyLayer = LayerMask.NameToLayer("Enemy");
        int targetLayer = enemyLayer >= 0 ? enemyLayer : 0;

        var triggers = UnityEngine.Object.FindObjectsByType<RoomEncounterTrigger>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var enemySet = new HashSet<GameObject>();
        foreach (var trig in triggers)
        {
            var list = GetPrivateField<List<GameObject>>(trig, "roomEnemies");
            if (list == null) continue;
            foreach (var e in list) if (e != null) enemySet.Add(e);
        }
        GameObject boss = GameObject.Find("Boss_HellfireLord");
        if (boss != null) enemySet.Add(boss);

        foreach (GameObject enemy in enemySet)
        {
            bool changed = false;
            foreach (Transform t in enemy.GetComponentsInChildren<Transform>(true))
            {
                if (t.gameObject.layer == vmLayer || t.gameObject.layer == bodyLayer)
                {
                    t.gameObject.layer = targetLayer;
                    changed = true;
                }
            }

            Collider col = enemy.GetComponentInChildren<Collider>(true);
            if (col == null)
            {
                CapsuleCollider cap = enemy.AddComponent<CapsuleCollider>();
                cap.height = 2f;
                cap.radius = 0.5f;
                cap.center = new Vector3(0f, 1f, 0f);
                cap.isTrigger = false;
                changed = true;
            }
            else if (col.isTrigger)
            {
                col.isTrigger = false;
                changed = true;
            }

            if (enemy.GetComponentInParent<Hellfire.Combat.IDamageable>() == null)
            {
                enemy.AddComponent<Hellfire.Combat.OfflineDummyHealth>();
                changed = true;
            }

            if (changed)
            {
                EditorUtility.SetDirty(enemy);
                fixedEnemies++;
                Debug.Log($"[TestMapAuditor] Fixed enemy '{enemy.name}' (Layer/Collider/Health).");
            }
        }

        EditorSceneManager.MarkSceneDirty(activeScene);
        EditorSceneManager.SaveScene(activeScene);
        Debug.Log($"[TestMapAuditor] Fix complete: {fixedGates} gates, {fixedEnemies} enemies updated and scene saved.");
    }

    [MenuItem("Hellfire/Audit TestMap Scene")]
    public static void RunAudit()
    {
        StringBuilder sb = new StringBuilder();
        Log(sb, "=== [AUDIT START] TestMap_phuoc.unity ===");

        try
        {
            Scene activeScene = SceneManager.GetActiveScene();
            if (activeScene.path != ScenePath)
            {
                if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                {
                    activeScene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                }
                else
                {
                    LogWarning(sb, "Audit cancelled by user before opening TestMap_phuoc.unity.");
                    FlushReport(sb);
                    return;
                }
            }

            if (!activeScene.IsValid())
            {
                LogError(sb, $"Failed to open scene: {ScenePath}");
                FlushReport(sb);
                return;
            }

            AuditComponentsAndMaterials(activeScene, sb);
            AuditSixStageStructure(sb);
            AuditPhysicsAndNavMesh(sb);
        }
        catch (Exception ex)
        {
            LogError(sb, $"Exception during audit: {ex}");
        }

        Log(sb, "=== [AUDIT END] ===");
        FlushReport(sb);
        Debug.Log($"[TestMapAuditor] Report saved to: {ReportPath}");
    }

    private static void AuditComponentsAndMaterials(Scene scene, StringBuilder sb)
    {
        Log(sb, "\n--- 1. SCENE STRUCTURE, MISSING SCRIPTS, PREFABS & MATERIALS ---");
        GameObject[] allObjects = Resources.FindObjectsOfTypeAll<GameObject>();
        int sceneObjCount = 0;
        int missingScripts = 0;
        int missingPrefabs = 0;
        int missingMats = 0;
        int errorShaders = 0;
        int missingBaseMaps = 0;

        foreach (GameObject go in allObjects)
        {
            if (go.scene != scene) continue;
            sceneObjCount++;

            if (PrefabUtility.IsPrefabAssetMissing(go))
            {
                missingPrefabs++;
                LogError(sb, $"Missing Prefab: {GetPath(go)}");
            }

            Component[] comps = go.GetComponents<Component>();
            for (int i = 0; i < comps.Length; i++)
            {
                if (comps[i] == null)
                {
                    missingScripts++;
                    LogError(sb, $"Missing Script on '{GetPath(go)}' (index {i})");
                }
            }

            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                Material[] mats = mr.sharedMaterials;
                if (mats == null || mats.Length == 0)
                {
                    missingMats++;
                    LogWarning(sb, $"MeshRenderer has no materials: {GetPath(go)}");
                }
                else
                {
                    for (int m = 0; m < mats.Length; m++)
                    {
                        Material mat = mats[m];
                        if (mat == null)
                        {
                            missingMats++;
                            LogError(sb, $"Null Material on '{GetPath(go)}' (slot {m})");
                            continue;
                        }
                        if (mat.shader != null && mat.shader.name == "Hidden/InternalErrorShader")
                        {
                            errorShaders++;
                            LogError(sb, $"Error Shader on '{GetPath(go)}' material '{mat.name}'");
                        }
                        if (mat.HasProperty("_BaseMap") && mat.GetTexture("_BaseMap") == null)
                        {
                            missingBaseMaps++;
                            LogWarning(sb, $"Missing _BaseMap on '{GetPath(go)}' material '{mat.name}'");
                        }
                    }
                }
            }
        }

        AudioListener[] listeners = UnityEngine.Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        EventSystem[] eventSystems = UnityEngine.Object.FindObjectsByType<EventSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        if (listeners.Length > 1) LogWarning(sb, $"Duplicate AudioListener: found {listeners.Length}");
        else LogOk(sb, $"AudioListener count: {listeners.Length}");

        if (eventSystems.Length > 1) LogWarning(sb, $"Duplicate EventSystem: found {eventSystems.Length}");
        else LogOk(sb, $"EventSystem count: {eventSystems.Length}");

        Log(sb, $"[SUMMARY] Objects={sceneObjCount}, MissingScripts={missingScripts}, MissingPrefabs={missingPrefabs}, MissingMats={missingMats}, ErrorShaders={errorShaders}, MissingBaseMaps={missingBaseMaps}");
    }

    private static void AuditSixStageStructure(StringBuilder sb)
    {
        Log(sb, "\n--- 2. 6-STAGE DUNGEON, GATES, TRIGGERS & HEIGHTS ---");

        GameObject root = GameObject.Find("Dungeon_6Stage_Root");
        if (root == null)
        {
            LogError(sb, "Dungeon_6Stage_Root not found in scene.");
        }
        else
        {
            string[] expected = {
                "Stage_01", "Connector_01", "Stage_02", "Connector_02",
                "Stage_03", "Connector_03", "Stage_04", "Connector_04",
                "Stage_05", "Connector_05", "Stage_06"
            };
            foreach (string prefix in expected)
            {
                Transform found = null;
                for (int i = 0; i < root.transform.childCount; i++)
                {
                    Transform child = root.transform.GetChild(i);
                    if (child.name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    {
                        found = child;
                        break;
                    }
                }
                if (found == null) LogError(sb, $"Missing stage/connector starting with '{prefix}' under Dungeon_6Stage_Root.");
                else LogOk(sb, $"Found '{found.name}' at {found.position}");
            }
        }

        for (int i = 1; i <= 5; i++)
        {
            string gateName = $"RoomGate_0{i}";
            GameObject gateGo = GameObject.Find(gateName);
            if (gateGo == null)
            {
                LogError(sb, $"Missing {gateName}");
                continue;
            }

            NetworkedRoomGate gate = gateGo.GetComponent<NetworkedRoomGate>();
            if (gate == null)
            {
                LogError(sb, $"{gateName} missing NetworkedRoomGate component.");
                continue;
            }

            bool isLocked = gate.isLocked.Value;
            if (isLocked) LogWarning(sb, $"{gateName} starts LOCKED (isLocked == true).");
            else LogOk(sb, $"{gateName} starts OPEN (isLocked == false).");

            AudioClip slam = GetPrivateField<AudioClip>(gate, "sfxGateSlam");
            AudioClip open = GetPrivateField<AudioClip>(gate, "sfxGateOpen");
            AudioClip bump = GetPrivateField<AudioClip>(gate, "sfxGateLockedBump");

            if (slam == null) LogWarning(sb, $"{gateName}: sfxGateSlam is NULL.");
            if (open == null) LogWarning(sb, $"{gateName}: sfxGateOpen is NULL.");
            if (bump == null) LogWarning(sb, $"{gateName}: sfxGateLockedBump is NULL.");

            bool hasTrigger = false;
            foreach (BoxCollider bc in gateGo.GetComponentsInChildren<BoxCollider>(true))
            {
                if (bc.isTrigger) { hasTrigger = true; break; }
            }
            if (!hasTrigger) LogWarning(sb, $"{gateName}: No BoxCollider with IsTrigger=true found for CharacterController bump.");
            else LogOk(sb, $"{gateName}: Trigger BoxCollider present.");
        }

        RoomEncounterTrigger[] triggers = UnityEngine.Object.FindObjectsByType<RoomEncounterTrigger>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (triggers.Length == 0) LogWarning(sb, "No RoomEncounterTrigger found in scene.");
        foreach (var trig in triggers)
        {
            var toLock = GetPrivateField<List<NetworkedRoomGate>>(trig, "gatesToLock");
            var toOpen = GetPrivateField<List<NetworkedRoomGate>>(trig, "gatesToOpenOnClear");
            var enemies = GetPrivateField<List<GameObject>>(trig, "roomEnemies");
            var gather = GetPrivateField<Transform>(trig, "coOpGatherPoint");

            int lockCount = toLock != null ? toLock.Count : 0;
            int openCount = toOpen != null ? toOpen.Count : 0;
            int enemyCount = enemies != null ? enemies.Count : 0;

            if (lockCount == 0) LogWarning(sb, $"{trig.name}: gatesToLock is empty.");
            if (openCount == 0) LogWarning(sb, $"{trig.name}: gatesToOpenOnClear is empty.");
            if (gather == null) LogWarning(sb, $"{trig.name}: coOpGatherPoint is NULL.");

            if (enemyCount == 0) LogError(sb, $"{trig.name}: roomEnemies is EMPTY! Gates will lock permanently unless an external spawner calls NotifyRoomCleared().");
            else LogOk(sb, $"{trig.name}: lock={lockCount}, open={openCount}, enemies={enemyCount}.");
        }

        string[] entities = { "Player_Offline", "StatsAltar", "WeaponWorkbench", "Boss_HellfireLord" };
        foreach (string eName in entities)
        {
            GameObject go = GameObject.Find(eName);
            if (go == null)
            {
                LogWarning(sb, $"Entity '{eName}' not found.");
                continue;
            }
            float y = go.transform.position.y;
            if (y < -0.05f) LogWarning(sb, $"{eName} may be SUNK below floor (Y={y:F2}).");
            else if (y > 0.5f) LogWarning(sb, $"{eName} may be FLOATING (Y={y:F2}).");
            else LogOk(sb, $"{eName} height OK (Y={y:F2}).");
        }
    }

    private static void AuditPhysicsAndNavMesh(StringBuilder sb)
    {
        Log(sb, "\n--- 3. CONNECTOR RAYCASTS & NAVMESH ---");

        for (int i = 1; i <= 5; i++)
        {
            GameObject conn = GameObject.Find($"Connector_0{i}");
            if (conn == null)
            {
                LogWarning(sb, $"Connector_0{i} not found for raycast.");
                continue;
            }
            Vector3 c = conn.transform.position;
            Vector3 origin = new Vector3(c.x, 1.5f, c.z - 2.5f);
            if (Physics.Raycast(origin, Vector3.forward, out RaycastHit hit, 5f))
            {
                LogWarning(sb, $"Connector_0{i} Raycast hit '{hit.collider.name}' at {hit.point} (dist={hit.distance:F2}m).");
            }
            else
            {
                LogOk(sb, $"Connector_0{i} clear at Y=1.5m.");
            }
        }

        NavMeshSurface[] surfaces = UnityEngine.Object.FindObjectsByType<NavMeshSurface>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (surfaces.Length == 0) LogWarning(sb, "No NavMeshSurface found in scene.");
        foreach (var s in surfaces)
        {
            if (s.navMeshData == null) LogError(sb, $"NavMeshSurface '{s.name}' has NO baked NavMeshData!");
            else LogOk(sb, $"NavMeshSurface '{s.name}' has NavMeshData '{s.navMeshData.name}'.");
        }

        GameObject player = GameObject.Find("Player_Offline");
        GameObject boss = GameObject.Find("Boss_HellfireLord");
        if (player != null && boss != null)
        {
            NavMeshPath path = new NavMeshPath();
            NavMesh.CalculatePath(player.transform.position, boss.transform.position, NavMesh.AllAreas, path);
            if (path.status == NavMeshPathStatus.PathComplete)
            {
                LogOk(sb, $"NavMeshPath Player_Offline -> Boss_HellfireLord: PathComplete ({path.corners.Length} corners).");
            }
            else
            {
                string lastCorner = path.corners.Length > 0 ? path.corners[path.corners.Length - 1].ToString() : "N/A";
                LogError(sb, $"NavMeshPath Player_Offline -> Boss_HellfireLord: {path.status}! Last reachable corner: {lastCorner}");
            }
        }
        else
        {
            LogWarning(sb, "Skipped NavMesh.CalculatePath (Player_Offline or Boss_HellfireLord missing).");
        }
    }

    private static T GetPrivateField<T>(object obj, string fieldName) where T : class
    {
        FieldInfo fi = obj.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        return fi != null ? fi.GetValue(obj) as T : null;
    }

    private static string GetPath(GameObject go)
    {
        string path = go.name;
        Transform p = go.transform.parent;
        while (p != null) { path = p.name + "/" + path; p = p.parent; }
        return path;
    }

    private static void Log(StringBuilder sb, string msg) { sb.AppendLine(msg); Debug.Log(msg); }
    private static void LogOk(StringBuilder sb, string msg) { string line = "[OK] " + msg; sb.AppendLine(line); Debug.Log(line); }
    private static void LogWarning(StringBuilder sb, string msg) { string line = "[WARNING] " + msg; sb.AppendLine(line); Debug.LogWarning(line); }
    private static void LogError(StringBuilder sb, string msg) { string line = "[ERROR] " + msg; sb.AppendLine(line); Debug.LogError(line); }

    private static void FlushReport(StringBuilder sb)
    {
        File.WriteAllText(ReportPath, sb.ToString(), Encoding.UTF8);
    }
}
