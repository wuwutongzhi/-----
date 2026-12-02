using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine.UIElements;

namespace DesktopGame.Editor
{
    internal sealed class AnonymousThreadEditor : SiteContentEditor
    {
        private static readonly string[] SectionNames = { "楼层" };

        protected override string AssetPath => "Assets/_Project/Config/AnonymousThreadContent.asset";
        protected override string SiteAddress => "www.nmb.com/44880434";
        protected override string[] Sections => SectionNames;
        protected override SerializedProperty Records => Data.FindProperty("_posts");
        protected override bool CanReorder => false;

        [MenuItem("DesktopGame/网页内容/nmb", false, 101)]
        private static void Open() => OpenWindow<AnonymousThreadEditor>("nmb 匿名帖编辑器");

        protected override void DrawSummary(VisualElement container) => Field(container, Data.FindProperty("_board"), "板块");

        protected override (string Title, string Secondary) Describe(SerializedProperty row) =>
            (TitleOr(Snippet(Text(row, "_body")), "未填写正文"), $"No.{Number(row, "_number")}   {Text(row, "_author")}");

        protected override void DrawRecord(VisualElement container, SerializedProperty row)
        {
            int number = Number(row, "_number");
            ReadOnly(container, "楼层编号", $"No.{number}");
            Fields(container, row, ("_author", "匿名 ID"), ("_timestamp", "时间显示"));
            var quote = At(row, "_quote");
            string path = quote.propertyPath;
            var choices = new List<int> { 0 };
            foreach (var other in Items(Records))
            {
                int earlier = Number(other, "_number");
                if (earlier == number)
                    break;
                choices.Add(earlier);
            }
            Pick(container, "引用楼层", choices, quote.intValue,
                next => ApplyChoice(path, prop => prop.intValue = next),
                target => target == 0 ? "无引用" : $"No.{target}");
            LongText(container, At(row, "_body"), "正文");
            SpriteField(container, At(row, "_attachment"), "附件图片");
            Field(container, At(row, "_attachmentName"), "附件文件名");
        }

        protected override void Initialize(SerializedProperty row, string key)
        {
            var previous = Items(Records).Take(Records.arraySize - 1).ToArray();
            int number = previous.Length == 0 ? 44880434 : previous.Max(post => Number(post, "_number")) + 1;
            Set(row, "_number", number);
            Set(row, "_author", Guid.NewGuid().ToString("N").Substring(0, 8));
            Set(row, "_timestamp", previous.Length == 0 ? string.Empty : Text(previous[^1], "_timestamp"));
            Set(row, "_quote", 0);
            Set(row, "_body", string.Empty);
            Set(row, "_attachment", (UnityEngine.Object)null);
            Set(row, "_attachmentName", string.Empty);
        }

        protected override string CannotDelete(SerializedProperty row)
        {
            int number = Number(row, "_number");
            if (row.propertyPath == Records.GetArrayElementAtIndex(0).propertyPath)
                return "主楼编号与帖子地址绑定。";
            return Items(Records).Any(post => Number(post, "_quote") == number) ? "还有楼层引用这条回复。" : null;
        }

        protected override IEnumerable<string> ValidateContent()
        {
            if (string.IsNullOrWhiteSpace(Data.FindProperty("_board").stringValue))
                yield return "请填写板块名称。";
            if (Records.arraySize == 0 || Number(Records.GetArrayElementAtIndex(0), "_number") != 44880434)
                yield return "帖子需要保留地址对应的主楼 No.44880434。";

            var earlier = new HashSet<int>();
            foreach (var row in Items(Records))
            {
                int number = Number(row, "_number");
                int quote = Number(row, "_quote");
                if (quote != 0 && !earlier.Contains(quote))
                    yield return $"No.{number} 的引用应指向已有的前序楼层。";
                if (number <= 0 || !earlier.Add(number))
                    yield return $"重复或无效的楼层编号：{number}";
                if (string.IsNullOrWhiteSpace(Text(row, "_author")) || string.IsNullOrWhiteSpace(Text(row, "_body")))
                    yield return $"No.{number} 缺少匿名 ID 或正文。";
                if (At(row, "_attachment").objectReferenceValue != null && string.IsNullOrWhiteSpace(Text(row, "_attachmentName")))
                    yield return $"No.{number} 的附件缺少文件名。";
            }
        }
    }
}
