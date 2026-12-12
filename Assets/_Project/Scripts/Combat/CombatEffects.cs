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
        private readonly Tracer[] _flights = new Tracer[TracerCapacity];
        private struct Tracer
        {
            public Vector3 Origin, End;
            public float Start, Duration, Length;
            public Color Tint;
        }
        private ParticleSystem _sparks, _dust;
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

        internal static void DrawTracer(Vector3 from, Vector3 to, float duration, byte slot)
        {
            WarmPool();
            if (_instance == null) return;
            var pool = _instance;
            int slotIndex = pool._nextTracer;
            pool._nextTracer = (slotIndex + 1) % TracerCapacity;
            var line = pool._tracers[slotIndex];
            if ((to - from).sqrMagnitude < .015f) return;
            float width = slot == 3 ? .017f : .012f;
            line.startWidth = width * .26f;
            line.endWidth = width;
            pool._flights[slotIndex] = new Tracer
            {
                Origin = from,
                End = to,
                Start = Time.time,
                Duration = Mathf.Max(.065f, duration),
                Length = slot == 2 ? 1.35f : 1.85f,
                Tint = slot == 0 ? new Color(1f, .57f, .38f, .82f) : new Color(1f, .78f, .42f, .76f)
            };
            pool.PositionTracer(slotIndex, Time.time);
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

        internal static void Muzzle(Vector3 origin, Vector3 direction, string weaponId)
        {
            WarmPool();
            if (_instance == null) return;
            Vector3 tangent = Vector3.Cross(direction, Vector3.up).normalized;
            (int count, float reach, float size, Color hue) = weaponId switch
            {
                "smg" => (3, 5.4f, .019f, new Color(1f, .73f, .37f, .74f)),
                "shotgun" => (6, 6.3f, .035f, new Color(1f, .57f, .27f, .83f)),
                "rifle" => (4, 8.5f, .024f, new Color(1f, .82f, .52f, .82f)),
                _ => (3, 6.8f, .023f, new Color(1f, .54f, .32f, .81f))
            };
            var flash = new ParticleSystem.EmitParams
            {
                position = origin,
                startColor = hue,
                startSize = size,
                startLifetime = .045f
            };
            for (int i = 0; i < count; i++)
            {
                float spread = (i - (count - 1) * .5f) / count;
                flash.velocity = direction * reach + tangent * (spread * reach * .72f)
                    + Vector3.up * ((i % 2 == 0 ? -.18f : .22f) * reach);
                _instance._sparks.Emit(flash, 1);
            }
        }

        internal static void Impact(Vector3 origin, Vector3 normal, CombatSurface.Kind kind)
        {
            Color tint = kind switch
            {
                CombatSurface.Kind.Metal => new Color(1f, .71f, .32f, .91f),
                CombatSurface.Kind.Ice => new Color(.68f, .88f, 1f, .83f),
                CombatSurface.Kind.Flesh => new Color(.87f, .43f, .31f, .72f),
                _ => new Color(.68f, .55f, .41f, .76f)
            };
            Emit(origin, normal, tint, kind == CombatSurface.Kind.Metal);
            if (_instance == null || kind == CombatSurface.Kind.Metal) return;

            int count = GameSettings.UsesPerformanceProfile ? 2 : 3;
            var mote = new ParticleSystem.EmitParams
            {
                position = origin + normal * .045f,
                startSize = kind == CombatSurface.Kind.Stone ? .085f : .057f,
                startColor = new Color(tint.r, tint.g, tint.b, .38f),
                startLifetime = kind == CombatSurface.Kind.Flesh ? .14f : .25f
            };
            for (int i = 0; i < count; i++)
            {
                mote.velocity = (normal + Vector3.up * (.28f + i * .24f)) * (.52f + .12f * i);
                _instance._dust.Emit(mote, 1);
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
                _tracers[i] = line;
            }

            _sparks = CreateParticles("Combat Sparks", 72, ParticleSystemRenderMode.Stretch);
            _dust = CreateParticles("Impact Dust", 24, ParticleSystemRenderMode.Billboard);
            enabled = false;
        }

        private ParticleSystem CreateParticles(string label, int capacity, ParticleSystemRenderMode mode)
        {
            var burst = new GameObject(label);
            burst.transform.SetParent(transform, false);
            burst.SetActive(false);
            var particles = burst.AddComponent<ParticleSystem>();
            var main = particles.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = capacity;
            main.gravityModifier = mode == ParticleSystemRenderMode.Stretch ? .6f : .08f;
            var emission = particles.emission;
            emission.enabled = false;
            var shape = particles.shape;
            shape.enabled = false;
            var fade = particles.colorOverLifetime;
            fade.enabled = true;
            fade.color = new Gradient
            {
                colorKeys = new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                alphaKeys = new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(.8f, .4f), new GradientAlphaKey(0, 1) }
            };
            var renderer = burst.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = _material;
            renderer.renderMode = mode;
            renderer.velocityScale = .15f;
            renderer.lengthScale = 2f;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            burst.SetActive(true);
            return particles;
        }

        private void PositionTracer(int index, float now)
        {
            Tracer flight = _flights[index];
            float t = Mathf.Clamp01((now - flight.Start) / flight.Duration);
            // Allow the last visible frame to land exactly at the accepted impact.
            float travel = Mathf.Clamp01(.16f + t / .70f);
            Vector3 tip = Vector3.Lerp(flight.Origin, flight.End, travel);
            var line = _tracers[index];
            line.SetPosition(0, Vector3.MoveTowards(tip, flight.Origin, flight.Length));
            line.SetPosition(1, tip);
            Color glow = flight.Tint;
            glow.a *= 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.66f, 1f, t));
            line.endColor = glow;
            glow.a *= .12f;
            line.startColor = glow;
        }

        private void Update()
        {
            float now = Time.time;
            for (int i = 0; i < _tracers.Length; i++)
            {
                if (!_tracers[i].enabled) continue;
                if (now < _flights[i].Start + _flights[i].Duration)
                    PositionTracer(i, now);
                else
                {
                    _tracers[i].enabled = false;
                    _activeTracers--;
                }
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
