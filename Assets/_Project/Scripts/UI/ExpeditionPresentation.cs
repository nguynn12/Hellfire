using Hellfire.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;

namespace Hellfire.UI
{
    internal static class ExpeditionPresentation
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            SceneManager.sceneLoaded -= Install;
            SceneManager.sceneLoaded += Install;
        }

        private static void Install(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != GameManager.MineScene && scene.name != GameManager.CitadelScene) return;

            if (!Object.FindAnyObjectByType<GameplayHUD>() &&
                Resources.Load<GameObject>("Expedition/SharedHud") is { } hud)
            {
                var instance = Object.Instantiate(hud);
                instance.AddComponent<ExpeditionContextHUD>();
            }

            if (scene.name == GameManager.CitadelScene)
            {
                foreach (var root in scene.GetRootGameObjects())
                {
                    foreach (var camera in root.GetComponentsInChildren<Camera>(true))
                    {
                        if (camera.gameObject.name != "Main Camera" || camera.GetComponentInParent<Player.PlayerMovement>()) continue;
                        camera.enabled = false;
                        if (camera.TryGetComponent<AudioListener>(out var listener)) listener.enabled = false;
                    }
                }
                InstallFacility("Stage_03_StatsAltarHub", "StatsAltar");
                InstallFacility("Stage_05_WeaponWorkbenchHub", "WeaponWorkbench");
            }

            foreach (var root in scene.GetRootGameObjects())
                foreach (var label in root.GetComponentsInChildren<TMP_Text>(true))
                    if (InfernalTheme.Regular && InfernalTheme.Regular.material)
                    {
                        label.font = InfernalTheme.Regular;
                        label.fontSharedMaterial = InfernalTheme.Regular.material;
                    }

            if (!Object.FindAnyObjectByType<EventSystem>())
            {
                var events = new GameObject("EventSystem", typeof(EventSystem));
                events.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();
            }
        }

        private static void InstallFacility(string stageName, string resource)
        {
            var stage = GameObject.Find(stageName);
            var model = Resources.Load<GameObject>("Expedition/" + resource);
            if (!stage || !model || stage.transform.Find("FacilityPoint")) return;

            Vector3 point = stage.transform.position;
            foreach (var floor in stage.GetComponentsInChildren<Collider>())
            {
                var bounds = floor.bounds;
                if (bounds.size.x < 4f || bounds.size.z < 4f || bounds.size.y > 1f) continue;
                point = new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
                break;
            }

            var instance = Object.Instantiate(model, point, stage.transform.rotation, stage.transform);
            instance.name = "FacilityPoint";
        }
    }
}
