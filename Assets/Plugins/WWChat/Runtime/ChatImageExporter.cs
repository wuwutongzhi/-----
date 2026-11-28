using System;
using System.IO;
using UnityEngine;

namespace WWChat
{
    /// <summary>
    /// Saves any Unity Sprite (including non-Read/Write textures and atlas-cropped sprites) cleanly to a local PNG file.
    /// </summary>
    public static class ChatImageExporter
    {
        public static bool SaveSpriteToLocal(Sprite sprite, string nameHint, out string savedPath, out string error)
        {
            savedPath = null;
            error = null;

            if (sprite == null || sprite.texture == null)
            {
                error = "无效的图片资源";
                return false;
            }

            try
            {
                byte[] pngBytes = EncodeSpriteToPng(sprite);
                if (pngBytes == null || pngBytes.Length == 0)
                {
                    error = "图片编码失败";
                    return false;
                }

                string folder = ResolveDownloadFolder();
                Directory.CreateDirectory(folder);

                string safeHint = SanitizeFileName(string.IsNullOrWhiteSpace(nameHint) ? sprite.name : nameHint);
                string fileName = $"{safeHint}_{DateTime.Now:yyyyMMdd_HHmmss}.png";
                savedPath = Path.Combine(folder, fileName);

                int suffix = 1;
                while (File.Exists(savedPath))
                {
                    savedPath = Path.Combine(folder, $"{safeHint}_{DateTime.Now:yyyyMMdd_HHmmss}_{suffix}.png");
                    suffix++;
                }

                File.WriteAllBytes(savedPath, pngBytes);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static void OpenContainingFolder(string filePath)
        {
            if (string.IsNullOrEmpty(filePath)) return;
            string dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                Application.OpenURL("file:///" + dir.Replace('\\', '/'));
        }

        public static string ResolveDownloadFolder()
        {
            try
            {
                string pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                if (!string.IsNullOrEmpty(pictures) && Directory.Exists(pictures))
                    return Path.Combine(pictures, "WWChat");
            }
            catch
            {
                // Fallback to persistentDataPath on restricted platforms
            }

            return Path.Combine(Application.persistentDataPath, "SavedImages");
        }

        private static byte[] EncodeSpriteToPng(Sprite sprite)
        {
            Texture2D source = sprite.texture;
            Rect rect = sprite.textureRect;
            int width = Mathf.Max(1, Mathf.RoundToInt(rect.width));
            int height = Mathf.Max(1, Mathf.RoundToInt(rect.height));

            // Blit through a temporary RenderTexture so non-readable / compressed textures export cleanly.
            RenderTexture rt = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture prev = RenderTexture.active;
            Texture2D readable = null;
            try
            {
                Graphics.Blit(source, rt);
                RenderTexture.active = rt;

                readable = new Texture2D(width, height, TextureFormat.RGBA32, false);
                // RenderTexture origin is top-left on D3D/Metal/Vulkan when reading with ReadPixels?
                // Unity's ReadPixels always uses bottom-left origin in OpenGL-style coordinates after Graphics.Blit.
                int x = Mathf.Clamp(Mathf.RoundToInt(rect.x), 0, Mathf.Max(0, source.width - width));
                int y = Mathf.Clamp(Mathf.RoundToInt(rect.y), 0, Mathf.Max(0, source.height - height));
                readable.ReadPixels(new Rect(x, y, width, height), 0, 0);
                readable.Apply(false, false);
                return readable.EncodeToPNG();
            }
            finally
            {
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
                if (readable != null)
                {
                    if (Application.isPlaying)
                        UnityEngine.Object.Destroy(readable);
                    else
                        UnityEngine.Object.DestroyImmediate(readable);
                }
            }
        }

        private static string SanitizeFileName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return "ChatImage";
            string s = raw.Trim();
            foreach (char c in Path.GetInvalidFileNameChars())
                s = s.Replace(c, '_');
            return string.IsNullOrWhiteSpace(s) ? "ChatImage" : s;
        }
    }
}
