using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace eu.foodmission.platform.EditorTools
{
    /// <summary>
    /// Format placeholders such as {0}, {1} or {0:0.##} must survive translation unchanged (order may differ).
    /// Only which ones appear is compared, not how often: a plural repeats {0} once per form, and languages
    /// like Slovenian or Polish have more forms than English.
    /// A Smart plural {0:plural:a|b} counts as the token {0:plural}: its forms are translated text, and only
    /// the placeholders nested inside them ({} or {0}) are compared.
    /// </summary>
    public static class LocalizationPlaceholders
    {
        private static readonly Regex PluralOpening = new Regex(@"^\{([^{}:]+):plural:", RegexOptions.Compiled);

        public static bool Match(string reference, string translation)
        {
            string[] expected = Extract(reference);
            string[] actual = Extract(translation);
            return expected.SequenceEqual(actual);
        }

        public static string[] Extract(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return new string[0];
            }

            var tokens = new List<string>();
            var openings = new Stack<int>();
            var hasNested = new Stack<bool>();
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] == '{')
                {
                    if (hasNested.Count > 0)
                    {
                        hasNested.Pop();
                        hasNested.Push(true);
                    }
                    openings.Push(i);
                    hasNested.Push(false);
                }
                else if (text[i] == '}' && openings.Count > 0)
                {
                    int start = openings.Pop();
                    bool nested = hasNested.Pop();
                    string block = text.Substring(start, i - start + 1);
                    Match plural = PluralOpening.Match(block);
                    if (plural.Success)
                    {
                        tokens.Add("{" + plural.Groups[1].Value + ":plural}");
                    }
                    else if (!nested)
                    {
                        tokens.Add(block);
                    }
                }
            }

            return tokens
                .Distinct()
                .OrderBy(v => v, System.StringComparer.Ordinal)
                .ToArray();
        }
    }
}
