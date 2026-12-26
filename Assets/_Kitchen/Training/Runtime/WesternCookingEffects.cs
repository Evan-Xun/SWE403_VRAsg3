using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Kitchen.Training
{
    // One bounded, reusable mesh per effect. Nothing here participates in XR ray or grab tests.
    internal sealed class WesternCookingEffects
    {
        private sealed class Batch
        {
            private readonly Mesh mesh;
            private readonly MeshRenderer renderer;
            private readonly List<Vector3> points = new(1024);
            private readonly List<Color32> colors = new(1024);
            private readonly List<int> indices = new(4608);

            public Batch(Transform parent, string name, Material material, Vector3 origin = default)
            {
                var go = new GameObject(name);
                go.transform.SetParent(parent, false);
                go.transform.localPosition = origin;
                mesh = new Mesh { name = name };
                mesh.MarkDynamic();
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.enabled = false;
            }

            public void Clear()
            {
                points.Clear();
                colors.Clear();
                indices.Clear();
            }

            private void Vertex(Vector3 point, Color32 color)
            {
                points.Add(point);
                colors.Add(color);
            }

            private void Triangle(int a, int b, int c)
            {
                indices.Add(a);
                indices.Add(b);
                indices.Add(c);
            }

            public void Bead(Vector3 p, float radius, float height, Color32 color)
            {
                int k = points.Count;
                Vertex(p + Vector3.up * height, color);
                Vertex(p - Vector3.up * height, color);
                Vertex(p + Vector3.right * radius, color);
                Vertex(p + Vector3.forward * radius, color);
                Vertex(p - Vector3.right * radius, color);
                Vertex(p - Vector3.forward * radius, color);
                for (int i = 0; i < 4; i++)
                {
                    int a = k + 2 + i, b = k + 2 + (i + 1) % 4;
                    Triangle(k, b, a);
                    Triangle(k + 1, a, b);
                }
            }

            public void Tube(Vector3 bottom, Vector3 top, float r0, float r1, Color32 low, Color32 high, int sides = 6)
            {
                int k = points.Count;
                for (int i = 0; i < sides; i++)
                {
                    var dir = Radial(i * 2 * Mathf.PI / sides);
                    Vertex(bottom + dir * r0, low);
                    Vertex(top + dir * r1, high);
                    int a = k + 2 * i, b = k + 2 * ((i + 1) % sides);
                    Triangle(a, a + 1, b);
                    Triangle(b, a + 1, b + 1);
                }
            }

            public void Show()
            {
                renderer.enabled = points.Count > 0;
                if (!renderer.enabled) return;
                mesh.Clear();
                mesh.SetVertices(points);
                mesh.SetColors(colors);
                mesh.SetTriangles(indices, 0);
            }

            public void Dispose() => Object.Destroy(mesh);
        }

        private readonly Material material = new(Shader.Find("Sprites/Default"));
        private readonly Batch fire, stream, falling, coating;
        private readonly Transform chicken, parent;
        private struct Grain
        {
            public Vector3 position, velocity;
            public Color32 color;
            public float age;
        }
        private readonly Grain[] grains = new Grain[64];
        private int active, hits;
        private float emission;
        private readonly System.Random random = new();
        private float Sample() => (float)random.NextDouble();
        private static Vector3 Radial(float angle) => new(Mathf.Cos(angle), 0, Mathf.Sin(angle));

        public WesternCookingEffects(Transform root, Transform meat, Vector3 burner, Vector3 outlet)
        {
            parent = root;
            chicken = meat;
            fire = new Batch(root, "Burner 1 flame", material, root.InverseTransformPoint(burner));
            stream = new Batch(root, "Faucet stream", material, root.InverseTransformPoint(outlet));
            falling = new Batch(root, "Falling paprika", material);
            coating = new Batch(meat, "Paprika crust", material);
        }

        private bool burning, running;
        public void Burner(float angle, bool covered, float time)
        {
            if (angle < 12 && !burning) return;
            burning = angle >= 12;
            fire.Clear();
            if (burning)
            {
                float power = Mathf.InverseLerp(12, 180, angle);
                // Deflect the tips around the edge of the pan, below its rim.
                for (int i = 0; i < 28; i++)
                {
                    float phase = i * 2.4f;
                    float flicker = Mathf.Sin(time * 17 + phase) * .006f + Mathf.Sin(time * 27 - phase) * .004f;
                    var dir = Radial(i * Mathf.PI / 14);
                    var foot = dir * .067f;
                    var bend = dir * (covered ? .152f : .076f) + Vector3.up * .015f;
                    var tip = dir * (covered ? .171f : .089f) + Vector3.up * (.047f + power * .020f + flicker);
                    var blue = new Color32(27, 94, 255, 215);
                    var cyan = new Color32(55, 217, 255, 210);
                    fire.Tube(foot, bend, .007f, covered ? .014f : .008f, blue, cyan, 4);
                    fire.Tube(bend, tip, covered ? .014f : .008f, .0004f, cyan,
                        i % 5 == 0 ? new Color32(255, 176, 56, 170) : new Color32(30, 89, 255, 55), 5);
                    fire.Tube(bend, Vector3.Lerp(bend, tip, .58f), .006f, .0005f,
                        new Color32(185, 251, 255, 255), blue, 4);
                }
            }
            fire.Show();
        }

        public void Faucet(bool open, float time)
        {
            if (!open && !running) return;
            running = open;
            stream.Clear();
            if (open)
            {
                var end = Vector3.down * .48f;
                var glint = new Color32(212, 251, 255, 220);
                stream.Tube(end, Vector3.zero, .007f, .010f,
                    new Color32(92, 207, 255, 100), new Color32(58, 181, 243, 158), 10);
                for (int i = 0; i < 17; i++)
                {
                    var dir = Radial(i * 2.4f);
                    float t = Mathf.Repeat(time * 3.1f + i * .618f, 1);
                    stream.Bead(end * (t * (.42f + .58f * t)) + dir * .007f, .002f, .014f, glint);
                    stream.Bead(end + dir * (.059f * t) + Vector3.up * (.14f * t * (1 - t)), .003f, .004f, glint);
                }
            }
            stream.Show();
        }

        public void FreshChicken()
        {
            hits = active = 0;
            emission = 0;
            coating.Clear();
            coating.Show();
            falling.Clear();
            falling.Show();
        }

        // Match the two overlapping ellipsoids used by CreateFood.
        private static float Surface(float x, float z)
        {
            float a = 1 - x*x/(.1005f*.1005f) - z*z/(.060f*.060f);
            x -= .054f;
            z -= .009f;
            float b = 1 - x*x/(.065f*.065f) - z*z/(.0465f*.0465f);
            return Mathf.Max(a > 0 ? .034f * Mathf.Sqrt(a) : -1,
                b > 0 ? .0255f * Mathf.Sqrt(b) - .008f : -1);
        }

        private Color32 SpiceColor() => random.Next(4) switch
        {
            0 => new Color32(255, 170, 38, 255),
            1 => new Color32(99, 36, 13, 255),
            _ => new Color32(194, 51, 12, 255)
        };

        public bool Pour(Transform jar, bool held, bool seasonable, float elapsed)
        {
            bool pouring = held && jar.up.y < -.06f;
            if (!pouring && active == 0) return hits >= 10;
            float dt = Mathf.Min(.05f, elapsed);
            emission = pouring ? emission + dt * 96 : 0;
            while (emission >= 1 && active < grains.Length)
            {
                emission--;
                var hole = Radial(random.Next(6) * Mathf.PI / 3) * .009f;
                grains[active++] = new Grain {
                    position = jar.TransformPoint(Vector3.up * .067f + hole),
                    velocity = jar.up * .17f + Radial(Sample() * 6.28f) * (.32f * Sample()),
                    color = SpiceColor()
                };
            }

            int previous = hits;
            falling.Clear();
            for (int i = active - 1; i >= 0; i--)
            {
                ref var grain = ref grains[i];
                grain.age += dt;
                var start = chicken.InverseTransformPoint(grain.position);
                grain.velocity += Physics.gravity * dt;
                grain.position += grain.velocity * dt;
                var p = chicken.InverseTransformPoint(grain.position);
                float surface = Surface(p.x, p.z);
                if (seasonable && surface > -.01f && start.y >= surface && p.y <= surface)
                {
                    if (hits < 48)
                    {
                        hits++;
                        p.y = surface;
                        coating.Bead(p, .004f, .0025f, grain.color);
                        // Smaller flecks scatter away from the impact.
                        var q = Radial(2.4f * hits) * Mathf.Sqrt(Sample());
                        q = new Vector3(.094f * q.x, 0, .055f * q.z);
                        q.y = Surface(q.x, q.z);
                        coating.Bead(q, .0035f, .002f, SpiceColor());
                    }
                }
                else if (grain.age < .58f && parent.InverseTransformPoint(grain.position).y > .901f)
                {
                    falling.Bead(parent.InverseTransformPoint(grain.position), .0028f, .004f, grain.color);
                    continue;
                }
                grains[i] = grains[--active];
            }
            falling.Show();
            if (hits != previous) coating.Show();
            return hits >= 10;
        }

        public void Dispose()
        {
            fire.Dispose();
            stream.Dispose();
            falling.Dispose();
            coating.Dispose();
            Object.Destroy(material);
        }
    }
}
