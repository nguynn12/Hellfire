using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Unity.Netcode;

namespace ExcavationGame.Combat
{
    // Attach only to isolated zombie test scenes. No global navigation settings or baked assets change.
    [DefaultExecutionOrder(-10000)]
    public sealed class CodexZombieTestSceneNavigation : MonoBehaviour
    {
        private NavMeshData data;
        public Transform[] IgnoreFromBuild = System.Array.Empty<Transform>();
        public Bounds BuildBounds = new Bounds(Vector3.zero, new Vector3(160, 40, 160));
        private NavMeshDataInstance instance;
        private void Awake()
        {
            // Scene contains Player_Test. Prevent NGO also spawning its configured player prefab.
            // Configure at runtime before LocalTestHostBootstrap.Start; prefab defaults stay intact.
            var manager = GetComponent<NetworkManager>();
            if (manager != null && !manager.IsListening) manager.NetworkConfig.PlayerPrefab = null;
            var sources = new List<NavMeshBuildSource>();
            var markups = new List<NavMeshBuildMarkup>();
            foreach (var root in IgnoreFromBuild)
                if (root != null) markups.Add(new NavMeshBuildMarkup { root = root, ignoreFromBuild = true });
            foreach (var health in FindObjectsByType<Health>(FindObjectsSortMode.None))
                markups.Add(new NavMeshBuildMarkup { root = health.transform, ignoreFromBuild = true });
            NavMeshBuilder.CollectSources(null, ~0, NavMeshCollectGeometry.PhysicsColliders, 0, markups, sources);
            data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByID(0), sources,
                BuildBounds, Vector3.zero, Quaternion.identity);
            if (data != null) instance = NavMesh.AddNavMeshData(data);
            if (!instance.valid)
            {
                Debug.LogError("Could not build runtime NavMesh", this);
                return;
            }

            // Mine scenes serialize enemy agents disabled until the runtime surface exists.
            var run = FindAnyObjectByType<ExcavationRunController>();
            bool mine = run != null && run.gameObject.scene == gameObject.scene;
            var network = NetworkManager.Singleton;
            bool client = network != null && network.IsListening && !network.IsServer;
            int ready = 0;
            foreach (var agent in FindObjectsByType<NavMeshAgent>(FindObjectsSortMode.None))
            {
                if (agent.gameObject.scene != gameObject.scene) continue;
                if (!agent.enabled && (!mine || client || !agent.TryGetComponent<ExcavationGame.AI.EnemyStateMachine>(out _)))
                    continue;

                var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
                if (!NavMesh.SamplePosition(agent.transform.position, out var hit, 3f, filter))
                {
                    Debug.LogError($"No walkable spawn near {agent.name} at {agent.transform.position}", agent);
                    continue;
                }
                if (agent.enabled) agent.Warp(hit.position);
                else
                {
                    agent.transform.position = hit.position;
                    agent.enabled = true;
                }
                if (agent.isOnNavMesh) ready++;
                else Debug.LogError($"Agent could not join NavMesh: {agent.name}", agent);
            }
            Debug.Log($"Runtime NavMesh ready for {ready} agents", this);
        }
        private void OnDestroy()
        {
            if (instance.valid) instance.Remove();
            if (data != null) Destroy(data);
        }
    }
}
