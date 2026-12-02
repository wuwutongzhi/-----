using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace WWShader.Editor
{
    /// <summary>
    /// Bakes welded smooth normals into UV3 (tangent space) on a cloned Mesh asset so outlines
    /// never split along hard edges or UV seams, without mutating original FBX files.
    /// </summary>
    public static class WWZZZSmoothNormalBaker
    {
        [MenuItem("WW/Shader/ZZZ/Bake Smooth Normals To UV3 (Selected Meshes)", false, 213)]
        public static void BakeSelected()
        {
            int count = 0;
            foreach (Object obj in Selection.objects)
            {
                if (obj is Mesh mesh)
                {
                    string assetPath = AssetDatabase.GetAssetPath(mesh);
                    string dir = Path.GetDirectoryName(assetPath)?.Replace("\\", "/") ?? "Assets";
                    string outPath = $"{dir}/{mesh.name}_SmoothUV3.asset";
                    CreateSmoothNormalMeshAsset(mesh, outPath);
                    count++;
                }
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[WWZZZ] Baked tangent-space smooth normals to UV3 for {count} mesh(es).");
        }

        public static Mesh CreateSmoothNormalMeshAsset(Mesh source, string outputAssetPath)
        {
            if (source == null)
                return null;

            string dir = Path.GetDirectoryName(outputAssetPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(outputAssetPath);
            Mesh clone = Object.Instantiate(source);
            clone.name = Path.GetFileNameWithoutExtension(outputAssetPath);
            BakeSmoothNormalsIntoUV3(clone);

            if (existing != null)
            {
                EditorUtility.CopySerialized(clone, existing);
                Object.DestroyImmediate(clone);
                existing.UploadMeshData(false);
                EditorUtility.SetDirty(existing);
                return existing;
            }

            AssetDatabase.CreateAsset(clone, outputAssetPath);
            EditorUtility.SetDirty(clone);
            return clone;
        }

        public static void BakeSmoothNormalsIntoUV3(Mesh mesh)
        {
            if (mesh == null)
                return;

            Vector3[] verts = mesh.vertices;
            Vector3[] normals = mesh.normals;
            Vector4[] tangents = mesh.tangents;
            int count = verts.Length;

            if (normals == null || normals.Length != count)
            {
                mesh.RecalculateNormals();
                normals = mesh.normals;
            }
            if (tangents == null || tangents.Length != count)
            {
                mesh.RecalculateTangents();
                tangents = mesh.tangents;
            }

            var accum = new Dictionary<Vector3Int, Vector3>(count);
            for (int i = 0; i < count; i++)
            {
                Vector3Int key = Quantize(verts[i]);
                if (accum.TryGetValue(key, out Vector3 sum))
                    accum[key] = sum + normals[i];
                else
                    accum[key] = normals[i];
            }

            var uv3 = new List<Vector4>(count);
            for (int i = 0; i < count; i++)
            {
                Vector3 smoothN = accum[Quantize(verts[i])];
                smoothN = smoothN.sqrMagnitude > 1e-8f ? smoothN.normalized : normals[i];

                Vector3 n = normals[i].normalized;
                Vector4 t4 = tangents[i];
                Vector3 t = new Vector3(t4.x, t4.y, t4.z);
                t = (t - n * Vector3.Dot(n, t));
                t = t.sqrMagnitude > 1e-8f ? t.normalized : Vector3.right;
                Vector3 b = Vector3.Cross(n, t) * (t4.w < 0f ? -1f : 1f);

                // Encode smooth normal into vertex tangent space
                Vector3 ts = new Vector3(
                    Vector3.Dot(smoothN, t),
                    Vector3.Dot(smoothN, b),
                    Vector3.Dot(smoothN, n));
                ts = ts.sqrMagnitude > 1e-8f ? ts.normalized : Vector3.forward;
                uv3.Add(new Vector4(ts.x, ts.y, ts.z, 1f));
            }

            mesh.SetUVs(3, uv3);
        }

        private static Vector3Int Quantize(Vector3 p)
        {
            const float scale = 10000f;
            return new Vector3Int(
                Mathf.RoundToInt(p.x * scale),
                Mathf.RoundToInt(p.y * scale),
                Mathf.RoundToInt(p.z * scale));
        }
    }
}
