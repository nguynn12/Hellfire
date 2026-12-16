using UnityEngine;

namespace Hellfire.Combat
{
    // Visual-only props. The same transforms are visible from both player cameras.
    internal sealed class FloorReload
    {
        readonly Transform root, seated, spare;
        readonly Vector3 rest;
        readonly bool rifle;

        static float Ease(float a, float b, float t) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, t));

        internal static float Lift(float t) => Ease(0f,.21f,t) * (1f-Ease(.78f,1f,t));

        internal static ViewmodelPose Presentation(string id, float t)
        {
            if (id != "rifle" && id != "pistol") return default;
            bool large = id == "rifle";
            float lift = Lift(t);
            float tap = Ease(.70f,.755f,t) * (1f-Ease(.755f,.84f,t));
            return new ViewmodelPose(large ? new Vector3(.004f,.207f,.065f) :
                new Vector3(.034f,.106f,.048f),new Vector3(-6f,large ? -29f : -11f, large ? -47f : -33f))
                * lift + new ViewmodelPose(Vector3.up*.013f,new Vector3(-3f,0,0))*tap;
        }

        internal static FloorReload Bind(Transform root, bool rifle)
        {
            Transform prop = root.Find("Magazine");
            if (!prop && rifle)
            {
                foreach (var m in root.GetComponentsInChildren<MeshFilter>(true))
                    if (m.name == "mesh0 5") { prop = m.transform; break; }
            }
            if (!prop && !rifle) prop = BuildProp(root);
            return prop ? new FloorReload(root, prop, rifle) : null;
        }

        FloorReload(Transform root, Transform prop, bool rifle)
        {
            this.root = root;
            this.rifle = rifle;
            seated = prop;
            rest = prop.localPosition;
            spare = prop.parent.Find("Replacement");
            if (!spare)
            {
                spare = Object.Instantiate(prop,prop.parent);
                spare.name = "Replacement";
                if (!rifle)
                {
                    var block = new MaterialPropertyBlock();
                    for (int i=0; i<prop.childCount; i++)
                    {
                        prop.GetChild(i).GetComponent<Renderer>().GetPropertyBlock(block);
                        spare.GetChild(i).GetComponent<Renderer>().SetPropertyBlock(block);
                    }
                }
            }
            Reset();
        }

        internal void Reset()
        {
            if (seated) { seated.localPosition = rest; seated.gameObject.SetActive(true); }
            if (spare) spare.gameObject.SetActive(false);
        }

        internal void Sample(float t, ref Vector3 wrist, ref Quaternion facing, ref float curl, ref float thumb)
        {
            if (!seated || !spare) return;
            if (t <= 0 || t >= .98f) { Reset(); return; }
            float contact = Ease(.015f,.175f,t)*(1-Ease(.82f,.99f,t));
            float hold = Ease(.105f,.19f,t)*(1-Ease(.78f,.89f,t));
            bool outgoing = t < .46f;
            float slide = outgoing ? Ease(.18f,.36f,t) : 1-Ease(.605f,.755f,t);
            float away = outgoing ? Ease(.32f,.46f,t) : 1-Ease(.46f,.64f,t);
            var delta = root.rotation * new Vector3(0,-.161f,rifle ? .013f : -.036f)*slide
                + root.parent.rotation * new Vector3(-.06f,-.265f,.01f)*away;
            seated.gameObject.SetActive(outgoing);
            spare.gameObject.SetActive(!outgoing);
            var current = outgoing ? seated : spare;
            current.position = seated.parent.TransformPoint(rest) + delta;
            var grip = rifle ? new Vector3(-.041f,-.099f,-.094f) : new Vector3(-.042f,-.104f,-.145f);
            wrist = Vector3.Lerp(wrist,root.TransformPoint(grip)+delta,contact);
            var rotation = Quaternion.LookRotation(new Vector3(.32f,.08f,1f),new Vector3(-1f,-.15f,.32f));
            facing = Quaternion.Slerp(facing,root.rotation * rotation,contact);
            curl = Mathf.Lerp(curl,12f+47f*hold,contact);
            thumb = Mathf.Lerp(thumb,14f+44f*hold*(1-Ease(.757f,.827f,t)),contact);
        }

        static Transform BuildProp(Transform root)
        {
            var holder = new GameObject("Magazine").transform;
            holder.SetParent(root,false);
            holder.localPosition = new Vector3(0,-.093f,-.083f);
            holder.localRotation = Quaternion.Euler(13f,0,0);
            var source = root.GetComponentInChildren<MeshRenderer>();
            var block = new MaterialPropertyBlock();
            void Panel(Vector3 size, float y, Color color)
            {
                var piece = GameObject.CreatePrimitive(PrimitiveType.Cube);
                var collider = piece.GetComponent<Collider>();
                collider.enabled = false;
                Object.Destroy(collider);
                piece.layer = source.gameObject.layer;
                piece.transform.SetParent(holder,false);
                piece.transform.localPosition = Vector3.up*y;
                piece.transform.localScale = size;
                var r = piece.GetComponent<MeshRenderer>();
                r.sharedMaterial = source.sharedMaterial;
                block.SetTexture("_BaseMap",Texture2D.whiteTexture);
                block.SetTexture("_MainTex",Texture2D.whiteTexture);
                block.SetColor("_BaseColor",color);
                block.SetColor("_Color",color);
                block.SetColor("_EmissionColor",Color.black);
                r.SetPropertyBlock(block);
            }
            Panel(new Vector3(.018f,.083f,.032f),.041f,new Color(.37f,.38f,.41f));
            Panel(new Vector3(.025f,.009f,.041f),-.003f,new Color(.12f,.11f,.12f));
            Panel(new Vector3(.021f,.003f,.035f),.004f,new Color(.86f,.31f,.075f));
            return holder;
        }
    }
}
