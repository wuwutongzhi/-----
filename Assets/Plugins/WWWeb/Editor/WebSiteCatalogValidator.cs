using System;
using System.Collections.Generic;
using System.Linq;

namespace WWWeb.Editor
{
    internal static class WebSiteCatalogValidator
    {
        public static List<string> Validate(WebSiteCatalog catalog)
        {
            var issues = new List<string>();
            var pages = new[] { catalog.Home }.Concat(catalog.Pages).ToArray();
            var addresses = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var aliases = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < pages.Length; i++)
            {
                string address = pages[i]?.Url?.Trim();
                if (string.IsNullOrEmpty(address))
                    issues.Add($"{PageLabel(i, pages[i])}缺少地址。");
                else if (!addresses.TryAdd(address, i))
                    issues.Add($"{PageLabel(i, pages[i])}与{PageLabel(addresses[address], pages[addresses[address]])}使用了相同的地址「{address}」。");
            }

            for (int i = 0; i < pages.Length; i++)
            {
                var page = pages[i];
                if (page == null)
                    continue;

                string source = PageLabel(i, page);
                if (!string.IsNullOrWhiteSpace(page.Url))
                {
                    foreach (string alias in page.Aliases.Select(value => value?.Trim()).Distinct(StringComparer.OrdinalIgnoreCase))
                    {
                        if (string.IsNullOrEmpty(alias))
                            continue;
                        if (addresses.TryGetValue(alias, out int target) && target != i)
                            issues.Add($"{source}的别名「{alias}」被{PageLabel(target, pages[target])}的地址占用。");
                        if (!aliases.TryAdd(alias, i))
                            issues.Add($"{source}的别名「{alias}」也用于{PageLabel(aliases[alias], pages[aliases[alias]])}。");
                    }
                }

                foreach (var link in page.Links)
                    ValidateTarget(catalog, issues, source, link?.Label, link?.Target);
            }

            foreach (var news in catalog.News)
                ValidateTarget(catalog, issues, "首页新闻推荐", news?.Title, news?.Target);

            return issues;
        }

        private static string PageLabel(int index, WebPageDefinition page)
        {
            string title = string.IsNullOrWhiteSpace(page?.Title) ? "未命名" : page.Title;
            return index == 0 ? $"浏览器主页「{title}」" : $"第 {index} 个网页「{title}」";
        }

        private static void ValidateTarget(WebSiteCatalog catalog, List<string> issues, string source, string label, string target)
        {
            if (!catalog.Resolve(target).IsError)
                return;

            string reason = string.IsNullOrWhiteSpace(target) ? "缺少目标地址" : $"找不到目标「{target}」";
            issues.Add($"{source}的链接「{label}」{reason}。");
        }
    }
}
