using System;

using UnityEngine;
using UnityEngine.Localization.Settings;

namespace eu.foodmission.platform
{
    /// <summary>
    /// Local micro-learning content (proof of concept): Markdown per language in Resources/MicroLearnings,
    /// named "&lt;slug&gt;_&lt;lang&gt;.md", with images referenced as "MicroLearnings/&lt;slug&gt;_&lt;n&gt;".
    /// The content will move to the backend later; only the loading changes then.
    /// </summary>
    public static class MicroLearningContent
    {
        public const string ResourcesFolder = "MicroLearnings";
        public const string FallbackLanguage = "en";

        public readonly struct Document
        {
            public Document(string title, string body)
            {
                Title = title;
                Body = body;
            }

            public string Title { get; }
            public string Body { get; }
        }

        /// <summary>Loads the micro-learning in the app language, falling back to English. Null when missing.</summary>
        public static Document? Load(string slug)
        {
            string markdown = LoadMarkdown(slug, CurrentLanguage()) ?? LoadMarkdown(slug, FallbackLanguage);
            if (markdown == null)
            {
                Debug.LogError($"[MicroLearningContent] Missing micro-learning '{slug}'");
                return null;
            }
            return Split(markdown);
        }

        /// <summary>
        /// Takes the first level-1 heading out of the Markdown so it can be the screen title.
        /// Without one, the title is empty and the body is the whole text.
        /// </summary>
        public static Document Split(string markdown)
        {
            if (string.IsNullOrEmpty(markdown))
            {
                return new Document(string.Empty, string.Empty);
            }

            string text = markdown.Replace("\r\n", "\n");
            string[] lines = text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0)
                {
                    continue;
                }
                if (line.StartsWith("# ", StringComparison.Ordinal))
                {
                    string body = string.Join("\n", lines, i + 1, lines.Length - i - 1).Trim('\n');
                    return new Document(line.Substring(2).Trim(), body);
                }
                break;
            }
            return new Document(string.Empty, text.Trim('\n'));
        }

        private static string LoadMarkdown(string slug, string language)
        {
            var asset = Resources.Load<TextAsset>($"{ResourcesFolder}/{slug}_{language}");
            return asset != null ? asset.text : null;
        }

        private static string CurrentLanguage()
        {
            var locale = LocalizationSettings.SelectedLocale;
            if (locale == null)
            {
                return FallbackLanguage;
            }
            string code = locale.Identifier.Code;
            int dash = code.IndexOf('-');
            return dash > 0 ? code.Substring(0, dash) : code;
        }
    }
}
