using System;
using System.Collections.Generic;

namespace DesktopGame
{
    /// <summary>
    /// Stateless extension-driven file morphing and effective-kind resolution.
    /// Archives valid payloads into CrossPayloads before switching extensions so players can revert losslessly.
    /// </summary>
    internal static class ComputerFileMorpher
    {
        public static void ApplyExtensionConversion(ComputerFileRecord record, string targetExt)
        {
            record.CrossPayloads ??= new List<ComputerFileCrossPayload>();

            ComputerFileKind currentKind = GetEffectiveKind(record);
            ComputerFileKind targetKind = ComputerFileExtensions.ResolveKind(targetExt);

            // 1) Archive current valid state so player can always revert extension losslessly
            if (currentKind != ComputerFileKind.Corrupted)
            {
                UpsertCrossPayload(record.CrossPayloads, new ComputerFileCrossPayload
                {
                    Extension = record.Extension,
                    TextContent = record.TextContent,
                    ImageKey = record.ImageKey,
                    VideoKey = record.VideoKey,
                    Subtitle = record.Subtitle
                });
            }

            // 2) Try exact extension match in CrossPayloads, then same-kind match
            ComputerFileCrossPayload matched = FindCrossPayload(record.CrossPayloads, targetExt, targetKind);
            if (matched != null)
            {
                record.TextContent = matched.TextContent;
                record.ImageKey = matched.ImageKey;
                record.VideoKey = matched.VideoKey;
                record.Subtitle = matched.Subtitle;
                record.IsCorrupted = targetKind == ComputerFileKind.Corrupted;
                return;
            }

            // 3) Live text-based conversion between .txt <-> .story/.md (inspired by .npg <-> .stp)
            if ((currentKind == ComputerFileKind.Text && targetKind == ComputerFileKind.Story) ||
                (currentKind == ComputerFileKind.Story && targetKind == ComputerFileKind.Text))
            {
                record.IsCorrupted = false;
                if (targetKind == ComputerFileKind.Story && string.IsNullOrEmpty(record.ImageKey))
                    record.ImageKey = ComputerFileSystemStore.ImageKeyVivianLogo;
                return;
            }

            // Also check if an archived Text/Story payload exists when reviving from .err to .txt/.story
            if (targetKind == ComputerFileKind.Text || targetKind == ComputerFileKind.Story)
            {
                var textLike = FindTextLikePayload(record.CrossPayloads);
                if (textLike != null)
                {
                    record.TextContent = textLike.TextContent;
                    record.ImageKey = targetKind == ComputerFileKind.Story
                        ? (string.IsNullOrEmpty(textLike.ImageKey) ? ComputerFileSystemStore.ImageKeyVivianLogo : textLike.ImageKey)
                        : textLike.ImageKey;
                    record.Subtitle = textLike.Subtitle;
                    record.IsCorrupted = false;
                    return;
                }
            }

            // 4) No valid representation for target extension -> mark corrupted (original data remains safe in CrossPayloads)
            record.IsCorrupted = true;
            record.TextContent = string.Empty;
            record.ImageKey = string.Empty;
            record.VideoKey = string.Empty;
            record.Subtitle = string.Empty;
        }

        public static ComputerFileKind GetEffectiveKind(ComputerFileRecord rec)
        {
            if (rec.IsCorrupted)
                return ComputerFileKind.Corrupted;
            var kind = ComputerFileExtensions.ResolveKind(rec.Extension);
            if (kind == ComputerFileKind.Image && string.IsNullOrEmpty(rec.ImageKey))
                return ComputerFileKind.Corrupted;
            if (kind == ComputerFileKind.Video && string.IsNullOrEmpty(rec.VideoKey))
                return ComputerFileKind.Corrupted;
            return kind;
        }

        private static void UpsertCrossPayload(List<ComputerFileCrossPayload> list, ComputerFileCrossPayload payload)
        {
            string normExt = ComputerFileExtensions.NormalizeExtension(payload.Extension);
            payload.Extension = normExt;
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(ComputerFileExtensions.NormalizeExtension(list[i].Extension), normExt, StringComparison.OrdinalIgnoreCase))
                {
                    list[i] = payload;
                    return;
                }
            }
            list.Add(payload);
        }

        private static ComputerFileCrossPayload FindCrossPayload(List<ComputerFileCrossPayload> list, string targetExt, ComputerFileKind targetKind)
        {
            string norm = ComputerFileExtensions.NormalizeExtension(targetExt);
            ComputerFileCrossPayload kindMatch = null;
            for (int i = 0; i < list.Count; i++)
            {
                var p = list[i];
                if (p == null) continue;
                string pExt = ComputerFileExtensions.NormalizeExtension(p.Extension);
                if (string.Equals(pExt, norm, StringComparison.OrdinalIgnoreCase))
                    return p;
                if (kindMatch == null && targetKind != ComputerFileKind.Corrupted && ComputerFileExtensions.ResolveKind(pExt) == targetKind)
                    kindMatch = p;
            }
            return kindMatch;
        }

        private static ComputerFileCrossPayload FindTextLikePayload(List<ComputerFileCrossPayload> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                var p = list[i];
                if (p == null) continue;
                var k = ComputerFileExtensions.ResolveKind(p.Extension);
                if (k == ComputerFileKind.Text || k == ComputerFileKind.Story)
                    return p;
            }
            return null;
        }
    }
}
