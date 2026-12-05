using Hellfire.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hellfire.Combat
{
    // Scene-owned effects. Tracers and sparks share one material and never create colliders.
    internal sealed class CombatEffects : MonoBehaviour
    {
        private const int TracerCapacity = 16;
        private static CombatEffects _instance;
        private readonly LineRenderer[] _tracers = new LineRenderer[TracerCapacity];
        private readonly float[] _expires = new float[TracerCapacity];
        private ParticleSystem _sparks;
        private Material _material;
        private int _nextTracer;
        private int _activeTracers;

        internal static void WarmPool()
        {
            if (_instance != null || Application.isBatchMode && SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                return;

            var shader = Shader.Find("Sprites/Default");
            if (shader == null || !shader.isSupported) return;
            _instance = new GameObject("Combat Effects").AddComponent<CombatEffects>();
            _instance.CreateRenderers(shader);
        }

        internal static void DrawTracer(Vector3 from, Vector3 to, float duration)
        {
            WarmPool();
            if (_instance == null) return;
            var pool = _instance;
            int slot = pool._nextTracer;
            pool._nextTracer = (slot + 1) % TracerCapacity;
            var line = pool._tracers[slot];
            line.SetPosition(0, from);
            line.SetPosition(1, to);
            pool._expires[slot] = Time.time + duration;
            if (!line.enabled) pool._activeTracers++;
            line.enabled = true;
            pool.enabled = true;
        }

        internal static void Emit(Vector3 origin, Vector3 surfaceNormal, Color tint, bool strong = false)
        {
            WarmPool();
            if (_instance == null) return;
            int count = GameSettings.UsesPerformanceProfile ? 3 : 6;
            if (strong) count += 2;
            Vector3 normal = surfaceNormal.sqrMagnitude > .01f ? surfaceNormal.normalized : Vector3.up;
            var tangent = Vector3.Cross(Mathf.Abs(normal.y) > .9f ? Vector3.right : Vector3.up, normal).normalized;
            var bitangent = Vector3.Cross(normal, tangent);
            var particle = new ParticleSystem.EmitParams
            {
                position = origin + normal * .025f,
                startColor = tint,
                startLifetime = strong ? .25f : .16f,
                startSize = strong ? .072f : .04f,
            };
            for (int i = 0; i < count; i++)
            {
                float angle = i * (2 * Mathf.PI / count);
                var spread = tangent * Mathf.Cos(angle) + bitangent * Mathf.Sin(angle);
                particle.velocity = (normal + spread * (strong ? 1.35f : .7f)) * (1.8f + .27f * i);
                _instance._sparks.Emit(particle, 1);
            }
        }

        private void CreateRenderers(Shader shader)
        {
            _material = new Material(shader) { name = "Combat Sparks and Tracers" };
            for (int i = 0; i < _tracers.Length; i++)
            {
                var line = new GameObject("Weapon Tracer").AddComponent<LineRenderer>();
                line.transform.SetParent(transform, false);
                line.enabled = false;
                line.sharedMaterial = _material;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.positionCount = 2;
                line.startWidth = .027f;
                line.endWidth = .008f;
                line.startColor = new Color(1f, .82f, .4f, .82f);
                line.endColor = new Color(1f, .42f, .14f, .12f);
                _tracers[i] = line;
            }

            var burst = new GameObject("Impact Sparks");
            burst.transform.SetParent(transform, false);
            burst.SetActive(false);
            _sparks = burst.AddComponent<ParticleSystem>();
            var main = _sparks.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 96;
            main.gravityModifier = .6f;
            var emission = _sparks.emission;
            emission.enabled = false;
            var shape = _sparks.shape;
            shape.enabled = false;
            var fade = _sparks.colorOverLifetime;
            fade.enabled = true;
            fade.color = new Gradient
            {
                colorKeys = new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                alphaKeys = new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(.8f, .4f), new GradientAlphaKey(0, 1) }
            };
            var renderer = burst.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = _material;
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = .15f;
            renderer.lengthScale = 2f;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            burst.SetActive(true);
            enabled = false;
        }

        private void Update()
        {
            float now = Time.time;
            for (int i = 0; i < _tracers.Length; i++)
            {
                if (!_tracers[i].enabled || now < _expires[i]) continue;
                _tracers[i].enabled = false;
                _activeTracers--;
            }
            if (_activeTracers == 0) enabled = false;
        }

        private void OnDestroy()
        {
            if (_material != null) Destroy(_material);
            if (_instance == this) _instance = null;
        }
    }
}
