using System.Collections;
using UnityEngine;

namespace ExcavationGame.Combat
{
    [RequireComponent(typeof(WeaponController))]
    public sealed class ExcavationShotTracer : MonoBehaviour
    {
        private WeaponController weapon;
        private LineRenderer line;
        private Material material;
        private Coroutine flight;

        private void Awake()
        {
            weapon = GetComponent<WeaponController>();
            var effect = new GameObject("Shot tracer");
            effect.transform.SetParent(transform, false);
            line = effect.AddComponent<LineRenderer>();
            line.enabled = false;
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            material.color = new Color(1f, .72f, .13f);
            line.sharedMaterial = material;
            line.startWidth = .012f;
            line.endWidth = .021f;
        }

        private void OnEnable() => weapon.OnTracerRequested += Draw;
        private void OnDisable()
        {
            weapon.OnTracerRequested -= Draw;
            if (flight != null) StopCoroutine(flight);
            line.enabled = false;
            flight = null;
        }

        private void OnDestroy() => Destroy(material);

        private void Draw(Vector3 start, Vector3 end)
        {
            if (flight != null) StopCoroutine(flight);
            flight = StartCoroutine(Travel(start, end));
        }

        private IEnumerator Travel(Vector3 start, Vector3 end)
        {
            float distance = Vector3.Distance(start, end);
            float length = Mathf.Min(.28f, 1.8f / Mathf.Max(distance, .01f));
            float duration = Mathf.Clamp(distance / 315f, .055f, .125f);
            line.enabled = true;
            for (float elapsed = 0; elapsed < duration + .022f; elapsed += Time.deltaTime)
            {
                float head = Mathf.Lerp(length, 1f + length, Mathf.Max(0f, elapsed - .022f) / duration);
                line.SetPosition(0, Vector3.Lerp(start, end, head - length));
                line.SetPosition(1, Vector3.Lerp(start, end, head));
                yield return null;
            }
            line.enabled = false;
            flight = null;
        }
    }
}
