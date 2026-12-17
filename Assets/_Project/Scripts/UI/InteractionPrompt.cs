using System.Collections.Generic;
using Hellfire.Combat;
using Hellfire.Networking;
using Hellfire.Player;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Hellfire.UI
{
    internal interface IWorldInteraction
    {
        string Prompt { get; }
        float HoldSeconds { get; }
        Vector3 InteractionPoint { get; }
        bool IsAvailable(Vector3 playerPosition);
        void Interact(PlayerMovement player);
        bool Confirmed { get; }
    }

    internal sealed class InteractionPrompt : MonoBehaviour
    {
        private static readonly HashSet<MonoBehaviour> Targets = new();
        private static readonly AnimationCurve Visibility = AnimationCurve.EaseInOut(0, 0, 1, 1);

        private CanvasGroup _group;
        private RectTransform _panel;
        private Image _fill;
        private Image _seal;
        private TMP_Text _caption;
        private Sprite _ringSprite;
        private Sprite _sealSprite;
        private PlayerMovement _player;
        private Health _health;
        private PlayerRevive _revive;
        private MonoBehaviour _worldTarget;
        private Health _reviveTarget;
        private float _elapsed;
        private float _visibility;
        private bool _holding;
        private bool _submitted;
        private float _confirmDeadline;
        private float _flashUntil;

        internal float Progress => _fill == null ? 0f : _fill.fillAmount;
        internal Component Target => _reviveTarget != null ? _reviveTarget : _worldTarget;

        internal static void Register(MonoBehaviour target) => Targets.Add(target);
        internal static void Unregister(MonoBehaviour target) => Targets.Remove(target);

        internal void Initialize()
        {
            var view = new GameObject("InteractionSeal", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
            view.transform.SetParent(transform, false);
            InfernalTheme.Place(view.transform, new Vector2(.5f, .5f), 0, 0, 256, 144);
            _group = view.GetComponent<CanvasGroup>();
            _panel = (RectTransform)view.transform;
            _group.interactable = false;
            _group.blocksRaycasts = false;
            _group.alpha = 0f;

            _ringSprite = CreateMask(.76f, .96f);
            _sealSprite = CreateMask(0f, .83f);
            _seal = AddImage("Seal", _sealSprite, new Color32(18, 14, 17, 242), 83);
            AddImage("Engraving", _ringSprite, new Color32(60, 42, 36, 230), 86);
            AddImage("Track", _ringSprite, new Color32(101, 73, 53, 255), 72);
            _fill = AddImage("HoldRing", _ringSprite, InfernalTheme.Gold, 72);
            _fill.type = Image.Type.Filled;
            _fill.fillMethod = Image.FillMethod.Radial360;
            _fill.fillOrigin = (int)Image.Origin360.Top;
            _fill.fillClockwise = true;
            _fill.fillAmount = 0f;

            var key = InfernalTheme.Label(_panel, "HoldKey", "E", 0, 0, 64, 58, 35);
            InfernalTheme.Type(key, 35, InfernalTheme.Bone, true);
            InfernalTheme.Panel(_panel, 256, 50, 0, -62);
            _caption = InfernalTheme.Label(_panel, "InteractionCaption", "", 0, -62, 236, 34, 24);
            InfernalTheme.Type(_caption, 24, InfernalTheme.Bone, true);
            view.SetActive(false);
        }

        private Image AddImage(string name, Sprite sprite, Color color, float diameter)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(_panel, false);
            InfernalTheme.Place(image.transform, new Vector2(.5f, .5f), 0, 0, diameter, diameter);
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static Sprite CreateMask(float inner, float outer)
        {
            const int size = 96;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Interaction seal mask" };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var position = new Vector2((x + .5f) / size, (y + .5f) / size) * 2f - Vector2.one;
                float radius = position.magnitude;
                float alpha = Mathf.Clamp01((outer - radius) * size * .5f + .5f);
                if (inner > 0f) alpha *= Mathf.Clamp01((radius - inner) * size * .5f + .5f);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect);
        }

        private void LateUpdate()
        {
            if (_group == null) return;
            var player = PlayerMovement.LocalInstance;
            if (player != _player)
            {
                ClearTarget();
                _player = player;
                _health = player == null ? null : player.GetComponent<Health>();
                _revive = player == null ? null : player.GetComponent<PlayerRevive>();
            }

            float now = Time.unscaledTime;
            if (player == null || _health == null || _health.IsDowned.Value || _health.IsDead.Value ||
                GameplayHUD.BlocksGameplayInput || GameManager.Instance?.CanPlayerMove() == false ||
                (!GameModeHelper.ForceOfflineMode && !player.IsSpawned) ||
                player.PlayerCamera == null || !player.PlayerCamera.isActiveAndEnabled)
            {
                ClearTarget();
                Present(false, 0f, false);
                return;
            }

            if (_submitted)
            {
                bool confirmed = _reviveTarget != null ? !_reviveTarget.IsDowned.Value && !_reviveTarget.IsDead.Value :
                    _worldTarget != null && ((IWorldInteraction)_worldTarget).Confirmed;
                if (confirmed && _flashUntil == 0f) _flashUntil = now + .17f;
                if ((_flashUntil > 0f && now < _flashUntil) || (_flashUntil == 0f && now < _confirmDeadline))
                {
                    Present(true, 1f, confirmed);
                    return;
                }
                ClearTarget();
            }

            if (Hellfire.Player.PlayerWallet.BlocksInput || (ShopModalUI.Instance != null && ShopModalUI.Instance.IsOpen) ||
                (ShrineChoiceModalUI.Instance != null && ShrineChoiceModalUI.Instance.IsOpen))
            {
                ClearTarget();
                Present(false, 0f, false);
                return;
            }

            Camera camera = player.PlayerCamera;
            Health teammate = _revive != null ? _revive.FindTarget(camera) : null;
            MonoBehaviour world = teammate == null ? FindWorld(player, camera) : null;
            if (!ReferenceEquals(teammate, _reviveTarget) || !ReferenceEquals(world, _worldTarget))
            {
                ClearTarget();
                _worldTarget = world;
                _reviveTarget = teammate;
                if (teammate != null) _caption.text = "Revive";
                else if (world != null) _caption.text = ((IWorldInteraction)world).Prompt;
            }

            if (world == null && teammate == null)
            {
                Present(false, 0f, false);
                return;
            }

            var input = Keyboard.current?.eKey;
            IWorldInteraction action = world as IWorldInteraction;
            float duration = teammate != null ? _revive.HoldSeconds : action.HoldSeconds;
            if (input != null && input.wasPressedThisFrame && input.isPressed)
            {
                _holding = true;
                _elapsed = 0f;
                if (teammate != null) _revive.Begin(teammate);
            }
            else if (_holding && input?.isPressed != true)
            {
                CancelHold();
            }
            else if (_holding)
            {
                _elapsed += Time.unscaledDeltaTime;
            }

            if (_holding && _elapsed >= duration)
            {
                _submitted = true;
                _holding = false;
                _confirmDeadline = now + 1f;
                if (teammate != null) _revive.Complete(teammate);
                else action.Interact(player);
                Present(true, 1f, false);
                return;
            }

            Present(true, _holding && duration > 0f ? _elapsed / duration : 0f, false);
        }

        private static MonoBehaviour FindWorld(PlayerMovement player, Camera camera)
        {
            MonoBehaviour selected = null;
            float best = 0f;
            Vector3 origin = player.transform.position;
            foreach (var candidate in Targets)
            {
                if (candidate == null || !candidate.isActiveAndEnabled) continue;
                var world = (IWorldInteraction)candidate;
                if (!world.IsAvailable(origin)) continue;
                float score = LookScore(camera, candidate, world.InteractionPoint);
                if (score <= best) continue;
                selected = candidate;
                best = score;
            }
            return selected;
        }

        internal static float LookScore(Camera camera, Component target, Vector3 point)
        {
            Vector3 direction = point - camera.transform.position;
            float distance = direction.magnitude;
            if (distance < .05f) return 1f;
            direction /= distance;
            float dot = Vector3.Dot(camera.transform.forward, direction);
            if (dot < .90f) return 0f;
            if (Physics.Raycast(camera.transform.position, direction, out var hit, distance,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                !hit.transform.IsChildOf(target.transform)) return 0f;
            return dot;
        }

        private void Present(bool shown, float progress, bool flash)
        {
            float next = Mathf.MoveTowards(_visibility, shown ? 1f : 0f, Time.unscaledDeltaTime * 9f);
            if (_visibility != next)
            {
                _visibility = next;
                float eased = Visibility.Evaluate(next);
                _group.alpha = eased;
                _panel.localScale = Vector3.one * Mathf.Lerp(.94f, 1f, eased);
            }
            if (_panel.gameObject.activeSelf != (next > 0f)) _panel.gameObject.SetActive(next > 0f);
            if (_fill.fillAmount != progress) _fill.fillAmount = progress;
            var sealColor = flash ? new Color32(87, 45, 27, 248) : new Color32(18, 14, 17, 242);
            if (_seal.color != (Color)sealColor) _seal.color = sealColor;
        }

        private void ClearTarget()
        {
            CancelHold();
            _worldTarget = null;
            _reviveTarget = null;
            _submitted = false;
            _flashUntil = 0f;
        }

        private void CancelHold()
        {
            if (_holding && _reviveTarget != null && _revive != null) _revive.Cancel(_reviveTarget);
            _holding = false;
            _elapsed = 0f;
        }

        private void OnDisable() => ClearTarget();

        private void OnDestroy()
        {
            if (_ringSprite != null)
            {
                Destroy(_ringSprite.texture);
                Destroy(_ringSprite);
            }
            if (_sealSprite != null)
            {
                Destroy(_sealSprite.texture);
                Destroy(_sealSprite);
            }
        }
    }
}
