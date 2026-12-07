// OWNER: TERRAIN agent (was World). Tiny procedural mesh builder.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DarkRoad
{
    public class MeshKit
    {
        public readonly List<Vector3> V = new List<Vector3>();
        public readonly List<Vector3> N = new List<Vector3>();
        public readonly List<Vector2> UV = new List<Vector2>();
        public readonly List<int> T = new List<int>();
        public int Count => V.Count;

        public void Clear() { V.Clear(); N.Clear(); UV.Clear(); T.Clear(); }

        /// Quad a-b-c-d, given COUNTER-clockwise as seen from the front (front normal = Cross(c-a, b-a)).
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
        {
            Vector3 n = (Vector3.Cross(c - a, b - a) + Vector3.Cross(d - a, b - a)).normalized;   // also valid when b == c (triangle)
            int i = V.Count;
            V.Add(a); V.Add(b); V.Add(c); V.Add(d);
            N.Add(n); N.Add(n); N.Add(n); N.Add(n);
            UV.Add(ua); UV.Add(ub); UV.Add(uc); UV.Add(ud);
            T.Add(i); T.Add(i + 2); T.Add(i + 1); T.Add(i); T.Add(i + 3); T.Add(i + 2);
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            Quad(a, b, c, d, new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0));
        }

        public void Box(Vector3 center, Quaternion rot, Vector3 size)
        {
            Vector3 h = size * 0.5f;
            Vector3 P(float x, float y, float z) => center + rot * new Vector3(x * h.x, y * h.y, z * h.z);
            Quad(P(-1, -1, 1), P(-1, 1, 1), P(1, 1, 1), P(1, -1, 1));     // +z
            Quad(P(1, -1, -1), P(1, 1, -1), P(-1, 1, -1), P(-1, -1, -1)); // -z
            Quad(P(1, -1, 1), P(1, 1, 1), P(1, 1, -1), P(1, -1, -1));     // +x
            Quad(P(-1, -1, -1), P(-1, 1, -1), P(-1, 1, 1), P(-1, -1, 1)); // -x
            Quad(P(-1, 1, -1), P(1, 1, -1), P(1, 1, 1), P(-1, 1, 1));     // +y
            Quad(P(-1, -1, 1), P(1, -1, 1), P(1, -1, -1), P(-1, -1, -1)); // -y
        }

        /// Quad with UVs in metres / tile (u along a->d, v along a->b) - for tiling PBR textures on walls/boxes.
        public void QuadTiled(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float tile)
        {
            float w = (d - a).magnitude / tile, h = (b - a).magnitude / tile;
            Quad(a, b, c, d, new Vector2(0, 0), new Vector2(0, h), new Vector2(w, h), new Vector2(w, 0));
        }

        /// Quad (or triangle when b == c) with planar UVs: u = dot(p, uAxis) / tile, v = p.y / tile (walls, gables).
        public void QuadPlanar(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 uAxis, float tile)
        {
            Vector2 U(Vector3 p) => new Vector2(Vector3.Dot(p, uAxis) / tile, p.y / tile);
            Quad(a, b, c, d, U(a), U(b), U(c), U(d));
        }

        /// Box whose faces carry world-size UVs (metres / tile), so tiled textures keep their real-world scale.
        public void BoxTiled(Vector3 center, Quaternion rot, Vector3 size, float tile)
        {
            Vector3 h = size * 0.5f;
            Vector3 P(float x, float y, float z) => center + rot * new Vector3(x * h.x, y * h.y, z * h.z);
            QuadTiled(P(-1, -1, 1), P(-1, 1, 1), P(1, 1, 1), P(1, -1, 1), tile);
            QuadTiled(P(1, -1, -1), P(1, 1, -1), P(-1, 1, -1), P(-1, -1, -1), tile);
            QuadTiled(P(1, -1, 1), P(1, 1, 1), P(1, 1, -1), P(1, -1, -1), tile);
            QuadTiled(P(-1, -1, -1), P(-1, 1, -1), P(-1, 1, 1), P(-1, -1, 1), tile);
            QuadTiled(P(-1, 1, -1), P(1, 1, -1), P(1, 1, 1), P(-1, 1, 1), tile);
            QuadTiled(P(-1, -1, 1), P(1, -1, 1), P(1, -1, -1), P(-1, -1, -1), tile);
        }

        /// Open cylinder/frustum along +y from base.
        public void Cylinder(Vector3 basePos, float height, float r0, float r1, int sides, float uvRepeatV = 1f)
        {
            int start = V.Count;
            for (int k = 0; k <= sides; k++)
            {
                float a = k / (float)sides * Mathf.PI * 2f;
                Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 n = (dir * height + Vector3.up * (r0 - r1)).normalized;
                V.Add(basePos + dir * r0); N.Add(n); UV.Add(new Vector2(k / (float)sides, 0f));
                V.Add(basePos + dir * r1 + Vector3.up * height); N.Add(n); UV.Add(new Vector2(k / (float)sides, uvRepeatV));
            }
            for (int k = 0; k < sides; k++)
            {
                int i0 = start + k * 2, i1 = i0 + 1, i2 = i0 + 2, i3 = i0 + 3;
                T.Add(i0); T.Add(i1); T.Add(i3); T.Add(i0); T.Add(i3); T.Add(i2);
            }
        }

        /// Cone with base disc (facing down), apex up.
        public void Cone(Vector3 basePos, float height, float radius, int sides, float twist)
        {
            int start = V.Count;
            Vector3 apex = basePos + Vector3.up * height;
            for (int k = 0; k <= sides; k++)
            {
                float a = (k / (float)sides) * Mathf.PI * 2f + twist;
                Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 n = (dir * height + Vector3.up * radius).normalized;
                V.Add(basePos + dir * radius); N.Add(n); UV.Add(new Vector2(k / (float)sides * 2f, 0f));
                V.Add(apex); N.Add(n); UV.Add(new Vector2(k / (float)sides * 2f, 1.5f));
            }
            for (int k = 0; k < sides; k++)
            {
                int i0 = start + k * 2, i1 = i0 + 1, i2 = i0 + 2;
                T.Add(i0); T.Add(i1); T.Add(i2);
            }
            // underside disc
            int c = V.Count;
            V.Add(basePos); N.Add(Vector3.down); UV.Add(new Vector2(0.5f, 0.5f));
            for (int k = 0; k < sides; k++)
            {
                float a = (k / (float)sides) * Mathf.PI * 2f + twist;
                V.Add(basePos + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius); N.Add(Vector3.down);
                UV.Add(new Vector2(Mathf.Cos(a) * 0.5f + 0.5f, Mathf.Sin(a) * 0.5f + 0.5f));
            }
            for (int k = 0; k < sides; k++)
            {
                int a = c + 1 + k, b = c + 1 + (k + 1) % sides;
                T.Add(c); T.Add(a); T.Add(b);
            }
        }

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name };
            if (V.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(V); m.SetNormals(N); m.SetUVs(0, UV); m.SetTriangles(T, 0);
            m.RecalculateBounds();
            m.RecalculateTangents();
            return m;
        }

        public static GameObject MakeObject(string name, Transform parent, Mesh mesh, Material mat, bool collider, bool castShadows = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            if (collider) go.AddComponent<MeshCollider>().sharedMesh = mesh;
            go.isStatic = true;
            return go;
        }
    }
}
