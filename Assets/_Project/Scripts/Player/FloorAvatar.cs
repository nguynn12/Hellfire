using System.Collections.Generic;
using System.Linq;
using Hellfire.Combat;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Hellfire.Player
{
    [DefaultExecutionOrder(1100)]
    public sealed class FloorAvatar : MonoBehaviour
    {
        [SerializeField, Range(.6f, 1.2f)] float handScale = .78f;
        public GameObject arms;
        public Mesh body, sleeves;
        public bool IsSwat { get; private set; }
        public bool ThirdPerson => follow && follow.enabled;
        internal bool SleeveView => eyes && !ThirdPerson && Expedition.Stage == 0;
        Camera eyes, follow;
        SkinnedMeshRenderer skin;
        Dictionary<string,Transform> bones;
        Vector3 previous, restHip;
        float phase, speed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register()
        {
            SceneManager.sceneLoaded -= Loaded;
            SceneManager.sceneLoaded += Loaded;
        }

        static void Loaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != Expedition.CoopMine && scene.name != Expedition.Lava && scene.name != Expedition.Ice) return;
            foreach (var p in FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None))
                Attach(p, GameModeHelper.CanLocalControl(p));
        }

        internal static void Attach(PlayerMovement player, bool local)
        {
            var scene = SceneManager.GetActiveScene().name;
            if (scene != Expedition.CoopMine && scene != Expedition.Lava && scene != Expedition.Ice) return;
            var identity = player.GetComponent<PlayerIdentity>();
            var choice = Expedition.Stage == 0 && identity ? identity.SelectedOperator.Value : PlayerIdentity.Operator.RedArmor;
            if (!OperatorKit.Installed(choice)) choice = OperatorKit.Default;
            string resource = choice switch
            {
                PlayerIdentity.Operator.Tactical => "MineSoldier",
                PlayerIdentity.Operator.Swat => "Swat",
                _ => "RedArmor"
            };
            var prefab = Resources.Load<GameObject>(resource)?.GetComponent<FloorAvatar>();
            if (!prefab) return;
            var placeholder = player.transform.Find("PlayerBodyMesh");
            if (placeholder) placeholder.gameObject.SetActive(false);
            var avatar = player.GetComponentInChildren<FloorAvatar>(true);
            if (avatar && avatar.name != prefab.name)
            {
                avatar.gameObject.SetActive(false);
                Destroy(avatar.gameObject);
                avatar = null;
            }
            if (!avatar)
            {
                avatar = Instantiate(prefab, player.transform, false);
                avatar.name = prefab.name;
                avatar.IsSwat = choice == PlayerIdentity.Operator.Swat;
                avatar.skin = avatar.GetComponent<SkinnedMeshRenderer>();
                avatar.bones = avatar.skin.bones.ToDictionary(t => t.name);
                // Both skins share these transforms. Apply once, before either camera renders.
                avatar.Bone("LeftHand").localScale *= avatar.handScale;
                avatar.Bone("RightHand").localScale *= avatar.handScale;
                avatar.previous = player.transform.position;
                avatar.restHip = avatar.bones["Hips"].localPosition;
            }
            if (!local)
            {
                if (!avatar.GetComponentInChildren<FpsArmsPresenter>(true))
                    Instantiate(prefab.arms, avatar.transform, false).GetComponent<FpsArmsPresenter>().BindRemote(avatar);
                return;
            }
            if (avatar.eyes) return;
            avatar.eyes = player.PlayerCamera;
            avatar.skin.sharedMesh = avatar.sleeves;
            var hands = Instantiate(prefab.arms, avatar.eyes.transform, false);
            hands.GetComponent<FpsArmsPresenter>().Bind(avatar);
        }

        public Transform Bone(string id) => bones[id];

        public void SetView(bool third)
        {
            if (!eyes) return;
            if (!follow)
            {
                follow = new GameObject("Shoulder camera").AddComponent<Camera>();
                follow.transform.SetParent(transform,false);
                follow.CopyFrom(eyes);
                follow.nearClipPlane = .04f;
                follow.fieldOfView = 67;
            }
            follow.enabled = third;
            eyes.enabled = !third;
            skin.sharedMesh = third ? body : sleeves;
        }

        void OnDisable()
        {
            if (eyes && ThirdPerson) eyes.enabled = true;
        }

        void LateUpdate()
        {
            if (bones == null) return;
            if (eyes && Keyboard.current != null && Keyboard.current.vKey.wasPressedThisFrame)
                SetView(!ThirdPerson);
            if (ThirdPerson)
            {
                var pivot = eyes.transform.position;
                var rot = eyes.transform.rotation;
                var delta = rot * new Vector3(.5f,.19f,-2.28f);
                float distance = delta.magnitude;
                if (Physics.SphereCast(pivot,.14f,delta.normalized,out var hit,distance,
                    ~LayerMask.GetMask("Player","PlayerBody","Viewmodel"),QueryTriggerInteraction.Ignore))
                    distance = Mathf.Max(.1f,hit.distance-.04f);
                follow.transform.SetPositionAndRotation(pivot + delta.normalized*distance, rot * Quaternion.Euler(8,0,0));
                skin.sharedMesh = distance < .45f ? sleeves : body;
            }
            float dt = Mathf.Max(.0001f,Time.deltaTime);
            Vector3 velocity = transform.InverseTransformDirection(transform.position-previous)/dt;
            previous = transform.position;
            velocity.y = 0;
            speed = Mathf.Lerp(speed,Mathf.Clamp01(velocity.magnitude/3),1-Mathf.Exp(-14*dt));
            phase += Mathf.Min(velocity.magnitude,6)*dt*2.8f;
            var axis = Vector3.Cross(Vector3.down,velocity.normalized);
            float stride = Mathf.Sin(phase)*speed;
            Bone("Hips").localPosition = restHip + Vector3.up*(.004f*Mathf.Sin(Time.time*2)-.035f*Mathf.Abs(stride));
            Walk("Left",axis,stride);
            Walk("Right",axis,-stride);
        }

        void Walk(string side, Vector3 axis, float step)
        {
            float knee = Mathf.Max(0,-step)*34;
            Bone(side+"UpLeg").localRotation = Quaternion.AngleAxis(step*28,axis)*Quaternion.Euler(-knee*.6f,0,0);
            Bone(side+"Leg").localRotation = Quaternion.Euler(knee,0,0);
            Bone(side+"Foot").localRotation = Quaternion.Euler(-knee*.4f,0,0);
        }
    }
}

