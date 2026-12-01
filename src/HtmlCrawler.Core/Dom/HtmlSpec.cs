using HtmlCrawler.Core.Collections;

namespace HtmlCrawler.Core.Dom
{
    /// <summary>Static knowledge about HTML elements.</summary>
    public static class HtmlSpec
    {
        private static readonly StringMap<bool> VoidElements = Build(
            "area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "param", "source", "track", "wbr");

        private static readonly StringMap<bool> RawTextElements = Build("script", "style");

        private static readonly StringMap<bool> PreformattedElements = Build("pre", "textarea");

        /// <summary>Elements that never have a closing tag (e.g. &lt;img&gt;).</summary>
        public static bool IsVoidElement(string name) => VoidElements.ContainsKey(name);

        /// <summary>Elements whose content is not parsed as HTML.</summary>
        public static bool IsRawTextElement(string name) => RawTextElements.ContainsKey(name);

        /// <summary>Elements where whitespace in text is significant.</summary>
        public static bool IsPreformatted(string name) => PreformattedElements.ContainsKey(name);

        private static StringMap<bool> Build(params string[] names)
        {
            var map = new StringMap<bool>(32);
            for (int i = 0; i < names.Length; i++)
            {
                map.Set(names[i], true);
            }

            return map;
        }
    }
}
