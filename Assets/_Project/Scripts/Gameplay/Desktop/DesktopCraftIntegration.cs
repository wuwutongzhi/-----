using System;
using System.Collections.Generic;
using UnityEngine;
using WWCraft;
using WWItem;

namespace DesktopGame
{
    public readonly struct DesktopFileVisualStyle
    {
        public readonly bool HasSpecialVisual;
        public readonly bool EnableGlowOutline;
        public readonly Color GlowOutlineColor;
        public readonly Color IconTintColor;
        public readonly bool HasCustomBadgeColor;
        public readonly Color BadgeColor;
        public readonly string BadgeText;
        public readonly Sprite CustomIconSprite;
        public readonly string SpecialDisplayName;

        public DesktopFileVisualStyle(
            bool hasSpecialVisual,
            bool enableGlowOutline,
            Color glowOutlineColor,
            Color iconTintColor,
            bool hasCustomBadgeColor,
            Color badgeColor,
            string badgeText,
            Sprite customIconSprite,
            string specialDisplayName)
        {
            HasSpecialVisual = hasSpecialVisual;
            EnableGlowOutline = enableGlowOutline;
            GlowOutlineColor = glowOutlineColor;
            IconTintColor = iconTintColor;
            HasCustomBadgeColor = hasCustomBadgeColor;
            BadgeColor = badgeColor;
            BadgeText = badgeText ?? string.Empty;
            CustomIconSprite = customIconSprite;
            SpecialDisplayName = specialDisplayName ?? string.Empty;
        }
    }

    /// <summary>
    /// Stateless bridge connecting DesktopGame's virtual filesystem to WWItem (ItemCatalog) and WWCraft (CraftEntry).
    /// </summary>
    public static class DesktopCraftHelper
    {
        public static bool TryCompileText(
            ItemCatalog catalog,
            string rawText,
            out ItemDefinition matchedItem,
            out SpecialTxtCompileRule matchedRule)
        {
            matchedItem = null;
            matchedRule = null;
            if (catalog == null || catalog.Items == null)
                return false;

            var items = catalog.Items;
            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                var payload = item?.GetPayload<DesktopFileItemPayload>();
                var rule = payload?.SpecialTxt;
                if (rule != null && rule.Enabled && rule.Matches(rawText))
                {
                    matchedItem = item;
                    matchedRule = rule;
                    return true;
                }
            }
            return false;
        }

        public static Sprite ResolveImageSprite(ItemCatalog catalog, string imageKey)
        {
            if (catalog == null || catalog.Items == null || string.IsNullOrEmpty(imageKey))
                return null;

            var items = catalog.Items;
            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                var fp = item?.GetPayload<DesktopFileItemPayload>();
                if (fp == null ||
                    string.IsNullOrEmpty(fp.ImageKey) ||
                    !string.Equals(fp.ImageKey, imageKey, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (item.Icon != null)
                    return item.Icon;
                if (fp.Asset is Sprite assetSprite)
                    return assetSprite;
            }
            return null;
        }

        public static CraftEntry BuildCraftEntry(ItemCatalog catalog, ComputerFileEntry file)
        {
            var tags = new List<string>();
            AddBaseKindTags(file.Kind, tags);

            string resolvedId = !string.IsNullOrEmpty(file.ItemId)
                ? file.ItemId.Trim()
                : (file.MaterialId?.Trim() ?? string.Empty);
            ItemDefinition resolvedItem = null;

            if (catalog != null)
            {
                // 1. Check compiled special .txt item (or dynamic compile fallback)
                if (!string.IsNullOrEmpty(file.CompiledRuleId) &&
                    catalog.TryGetItem(file.CompiledRuleId, out var compiledCandidate) &&
                    compiledCandidate?.GetPayload<DesktopFileItemPayload>()?.SpecialTxt?.Enabled == true)
                {
                    resolvedItem = compiledCandidate;
                }

                if (resolvedItem == null &&
                    file.Kind == ComputerFileKind.Text &&
                    TryCompileText(catalog, file.Content, out var liveItem, out _))
                {
                    resolvedItem = liveItem;
                }

                // 2. Check explicit ItemId / legacy MaterialId
                if (resolvedItem == null && !string.IsNullOrEmpty(resolvedId))
                    catalog.TryGetItem(resolvedId, out resolvedItem);

                // 3. Check BuiltInFileId / ImageKey bindings on DesktopFileItemPayload
                if (resolvedItem == null && catalog.Items != null)
                {
                    var items = catalog.Items;
                    for (int i = 0; i < items.Count; i++)
                    {
                        var item = items[i];
                        var fp = item?.GetPayload<DesktopFileItemPayload>();
                        if (fp == null) continue;

                        if (!string.IsNullOrEmpty(fp.BuiltInFileId) &&
                            string.Equals(fp.BuiltInFileId, file.Id, StringComparison.OrdinalIgnoreCase))
                        {
                            resolvedItem = item;
                            break;
                        }

                        if (file.Kind == ComputerFileKind.Image &&
                            !string.IsNullOrEmpty(fp.ImageKey) &&
                            string.Equals(fp.ImageKey, file.ImageKey, StringComparison.OrdinalIgnoreCase))
                        {
                            resolvedItem = item;
                            break;
                        }
                    }
                }
            }

            if (resolvedItem != null)
            {
                resolvedId = resolvedItem.Id?.Trim() ?? resolvedId;
                AppendUniqueTags(tags, resolvedItem.Tags);
            }

            if (string.IsNullOrEmpty(resolvedId))
                resolvedId = !string.IsNullOrEmpty(file.ImageKey) ? file.ImageKey : file.Id;

            return new CraftEntry(resolvedId, 1, tags, instanceKey: file.Id, payload: file);
        }

        public static DesktopFileVisualStyle ResolveVisualStyle(ItemCatalog catalog, ComputerFileEntry file)
        {
            if (catalog != null)
            {
                // 1. Archive item icon override (.zip)
                string archiveKey = !string.IsNullOrEmpty(file.ItemId) ? file.ItemId : file.MaterialId;
                if (file.Kind == ComputerFileKind.Archive &&
                    !string.IsNullOrEmpty(archiveKey) &&
                    catalog.TryGetItem(archiveKey, out var archiveItem) &&
                    archiveItem?.GetPayload<DesktopFileItemPayload>()?.Kind == ComputerFileKind.Archive &&
                    archiveItem.Icon != null)
                {
                    return new DesktopFileVisualStyle(
                        hasSpecialVisual: true,
                        enableGlowOutline: false,
                        glowOutlineColor: Color.clear,
                        iconTintColor: Color.white,
                        hasCustomBadgeColor: false,
                        badgeColor: Color.clear,
                        badgeText: null,
                        customIconSprite: archiveItem.Icon,
                        specialDisplayName: archiveItem.DisplayName);
                }

                // 2. Compiled special .txt glow visual
                if (file.Kind == ComputerFileKind.Text)
                {
                    string lookupId = !string.IsNullOrEmpty(file.CompiledRuleId)
                        ? file.CompiledRuleId
                        : (!string.IsNullOrEmpty(file.ItemId) ? file.ItemId : file.MaterialId);
                    if (!string.IsNullOrEmpty(lookupId) && catalog.TryGetItem(lookupId, out var textItem))
                    {
                        var sp = textItem?.GetPayload<DesktopFileItemPayload>()?.SpecialTxt;
                        if (sp != null && sp.Enabled)
                        {
                            return new DesktopFileVisualStyle(
                                hasSpecialVisual: true,
                                enableGlowOutline: sp.EnableGlowOutline,
                                glowOutlineColor: sp.GlowOutlineColor,
                                iconTintColor: sp.IconTintColor,
                                hasCustomBadgeColor: true,
                                badgeColor: sp.BadgeColor,
                                badgeText: string.IsNullOrWhiteSpace(sp.BadgeText) ? "★TXT" : sp.BadgeText,
                                customIconSprite: textItem.Icon,
                                specialDisplayName: textItem.DisplayName);
                        }
                    }
                }

                // 3. Static file visual override (.fbx / .act / .img / .txt)
                string itemKey = !string.IsNullOrEmpty(file.ItemId) ? file.ItemId : file.MaterialId;
                if (!string.IsNullOrEmpty(itemKey) && catalog.TryGetItem(itemKey, out var staticItem))
                {
                    var fp = staticItem?.GetPayload<DesktopFileItemPayload>();
                    Color tint = fp != null ? fp.IconTintColor : Color.white;
                    bool customBadge = fp != null && fp.UseAccentAsBadgeColor;
                    Color accent = fp != null ? fp.AccentColor : new Color(0.28f, 0.56f, 0.86f, 1f);
                    string badgeText = fp != null ? fp.CustomBadgeText : string.Empty;
                    bool hasAny = customBadge || tint != Color.white || !string.IsNullOrWhiteSpace(badgeText);

                    if (hasAny)
                    {
                        return new DesktopFileVisualStyle(
                            hasSpecialVisual: true,
                            enableGlowOutline: false,
                            glowOutlineColor: Color.clear,
                            iconTintColor: tint,
                            hasCustomBadgeColor: customBadge,
                            badgeColor: accent,
                            badgeText: badgeText,
                            customIconSprite: null,
                            specialDisplayName: staticItem.DisplayName);
                    }
                }
            }

            // Fallback glow if compiled file loaded before catalog lookup
            if (file.IsCompiledSpecialText)
            {
                return new DesktopFileVisualStyle(
                    hasSpecialVisual: true,
                    enableGlowOutline: true,
                    glowOutlineColor: new Color(0.24f, 0.88f, 1.0f, 0.96f),
                    iconTintColor: new Color(0.84f, 0.97f, 1.0f, 1.0f),
                    hasCustomBadgeColor: true,
                    badgeColor: new Color(0.08f, 0.68f, 0.86f, 0.98f),
                    badgeText: "★TXT",
                    customIconSprite: null,
                    specialDisplayName: file.CompiledRuleId);
            }

            return default;
        }

        public static void AddBaseKindTags(ComputerFileKind kind, List<string> tags)
        {
            switch (kind)
            {
                case ComputerFileKind.Text: AddUnique(tags, "File.Txt"); break;
                case ComputerFileKind.Story: AddUnique(tags, "File.Story"); break;
                case ComputerFileKind.Image: AddUnique(tags, "File.Img"); break;
                case ComputerFileKind.Video: AddUnique(tags, "File.Video"); break;
                case ComputerFileKind.Model: AddUnique(tags, "File.Fbx"); break;
                case ComputerFileKind.Action: AddUnique(tags, "File.Act"); break;
                case ComputerFileKind.Material: AddUnique(tags, "File.Mat"); break;
                case ComputerFileKind.Archive: AddUnique(tags, "File.Zip"); break;
                default: AddUnique(tags, "File.Corrupted"); break;
            }
        }

        private static void AppendUniqueTags(List<string> dest, List<string> src)
        {
            if (src == null) return;
            for (int i = 0; i < src.Count; i++)
                AddUnique(dest, src[i]);
        }

        private static void AddUnique(List<string> list, string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            string trimmed = value.Trim();
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i], trimmed, StringComparison.OrdinalIgnoreCase))
                    return;
            }
            list.Add(trimmed);
        }
    }
}
