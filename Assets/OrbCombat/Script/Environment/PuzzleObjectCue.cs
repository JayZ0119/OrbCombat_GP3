using UnityEngine;

namespace OrbCombat
{
    internal sealed class PuzzleObjectCue : MonoBehaviour
    {
        private static readonly Color Gold = new Color(1f, .77f, .23f);
        private static readonly Color Green = new Color(.36f, 1f, .61f);
        private Collider target;
        private LineRenderer outline;
        private LineRenderer[] boxEdges;
        private Material material;
        private int value;
        private bool complete, ring;
        private float flashUntil;

        internal static PuzzleObjectCue Attach(Collider collider, bool circle = false, bool fullBox = false)
        {
            var host = new GameObject("Interaction cue");
            host.transform.SetParent(collider.transform, false);
            var cue = host.AddComponent<PuzzleObjectCue>();
            cue.target = collider;
            cue.ring = circle;
            var shader = Shader.Find("Sprites/Default");
            if (shader)
            {
                cue.material = new Material(shader);
                cue.outline = cue.CreateLine(host, circle ? 40 : 4, true);
                if (fullBox && !circle && collider is BoxCollider)
                {
                    cue.boxEdges = new LineRenderer[5];
                    for (int i = 0; i < cue.boxEdges.Length; i++)
                    {
                        var edge = new GameObject(i == 0 ? "Bottom outline" : "Vertical edge");
                        edge.transform.SetParent(host.transform, false);
                        cue.boxEdges[i] = cue.CreateLine(edge, i == 0 ? 4 : 2, i == 0);
                    }
                }
            }
            return cue;
        }

        private LineRenderer CreateLine(GameObject host, int pointCount, bool loop)
        {
            var line = host.AddComponent<LineRenderer>();
            line.sharedMaterial = material;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.loop = loop;
            line.positionCount = pointCount;
            return line;
        }

        private static void ApplyPulse(LineRenderer line, Color tint, float width)
        {
            line.startColor = line.endColor = tint;
            line.startWidth = line.endWidth = width;
        }

        internal void Set(int progress, bool done = false)
        {
            if (progress != value || done != complete) flashUntil = Time.time + .18f;
            value = progress;
            complete = done;
        }

        private void LateUpdate()
        {
            if (!outline || !target) return;
            float pulse = .5f + .5f * Mathf.Sin(Time.unscaledTime * 3.4f);
            Color tint = complete ? Green : Gold;
            tint.a = Mathf.Lerp(.42f, 1f, pulse);
            if (Time.time < flashUntil) tint = Color.white;
            float width = Mathf.Lerp(.039f, .083f, pulse);
            ApplyPulse(outline, tint, width);
            Bounds bounds = target.bounds;
            if (ring)
            {
                for (int i = 0; i < outline.positionCount; i++)
                {
                    float a = i * 2f * Mathf.PI / outline.positionCount;
                    outline.SetPosition(i, bounds.center + new Vector3(
                        Mathf.Cos(a) * (bounds.extents.x + .065f),
                        bounds.extents.y + .07f,
                        Mathf.Sin(a) * (bounds.extents.z + .065f)));
                }
                return;
            }

            var box = (BoxCollider)target;
            Vector3 half = box.size * .5f;
            Transform basis = box.transform;
            float top = half.y + .04f;
            if (boxEdges != null)
            {
                half.x += .04f;
                half.z += .04f;
                foreach (LineRenderer edge in boxEdges)
                    ApplyPulse(edge, tint, width);
            }

            for (int i = 0; i < 4; i++)
            {
                float x = i < 2 ? -half.x : half.x;
                float z = i == 0 || i == 3 ? -half.z : half.z;
                Vector3 upper = basis.TransformPoint(box.center + new Vector3(x, top, z));
                outline.SetPosition(i, upper);
                if (boxEdges == null) continue;

                Vector3 lower = basis.TransformPoint(box.center + new Vector3(x, -half.y, z));
                lower += basis.up * .033f;
                boxEdges[0].SetPosition(i, lower);
                boxEdges[i + 1].SetPosition(0, lower);
                boxEdges[i + 1].SetPosition(1, upper);
            }
        }

        private void OnDestroy()
        {
            if (material) Destroy(material);
        }

        internal static void FitDesk(BoxCollider collider, Mesh mesh, Material material)
        {
            if (!mesh || !material) return;
            foreach (Renderer renderer in collider.GetComponentsInChildren<Renderer>(true))
                renderer.enabled = false;
            var child = new GameObject("Desk model");
            child.transform.SetParent(collider.transform, false);
            Bounds bounds = mesh.bounds;
            Vector3 size = collider.size;
            Vector3 fit = new Vector3(size.x / bounds.size.x, size.y / bounds.size.y, size.z / bounds.size.z);
            child.transform.localScale = fit;
            child.transform.localPosition = collider.center - Vector3.Scale(bounds.center, fit);
            child.AddComponent<MeshFilter>().sharedMesh = mesh;
            child.AddComponent<MeshRenderer>().sharedMaterial = material;
        }
    }
}
