using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace DesktopGame
{
    internal static class WebLinkText
    {
        private const string AddressPattern =
            @"(?<![a-z0-9_@./-])(?:https?://[a-z0-9][a-z0-9.-]*|www\.[a-z0-9][a-z0-9.-]*|[a-z0-9][a-z0-9.-]*\.local)" +
            @"(?![a-z0-9_-]|\.[a-z0-9])(?::[0-9]+)?(?:[/?#][a-z0-9/._~%?&=#@+\-,:;!$]*)?";

        private static readonly Regex Addresses = new(AddressPattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex ChatLinks = new(
            @"\[(?<label>[^\[\]\r\n]+)\]\((?<target>[^()\r\n]+)\)|" + AddressPattern,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly char[] TrailingPunctuation = { '.', ',', ':', ';', '!', '?' };

        public static string FindAddressAt(string text, int index)
        {
            foreach (Match match in Addresses.Matches(text))
            {
                if (match.Index > index)
                    break;

                string address = match.Value.TrimEnd(TrailingPunctuation);
                if (index < match.Index + address.Length)
                    return address;
            }

            return null;
        }

        public static bool TryCreateChatMarkup(string text, out string markup, out List<string> destinations)
        {
            markup = text;
            destinations = null;
            if (string.IsNullOrEmpty(text))
                return false;

            StringBuilder result = null;
            int cursor = 0;
            foreach (Match match in ChatLinks.Matches(text))
            {
                Group namedTarget = match.Groups["target"];
                string target = namedTarget.Success ? namedTarget.Value.Trim() : match.Value.TrimEnd(TrailingPunctuation);
                if (target.Length == 0)
                    continue;

                string label = namedTarget.Success ? match.Groups["label"].Value : target;
                result ??= new StringBuilder(text.Length);
                destinations ??= new List<string>();
                result.Append(text, cursor, match.Index - cursor);
                result.Append("<link=\"").Append(destinations.Count).Append("\"><color=#0067C0><u>");
                result.Append(label).Append("</u></color></link>");
                destinations.Add(target);
                cursor = match.Index + (namedTarget.Success ? match.Length : target.Length);
            }

            if (result == null)
                return false;

            result.Append(text, cursor, text.Length - cursor);
            markup = result.ToString();
            return true;
        }
    }
}
