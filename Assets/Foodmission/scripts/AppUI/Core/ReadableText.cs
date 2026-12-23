namespace eu.foodmission.platform
{
    /// <summary>USS has no line height: long texts to read get it from the rich text tag.</summary>
    public static class ReadableText
    {
        // Times the font size, so it follows the text size setting. The font's own is 1.17
        private const string LineHeight = "1.4em";

        /// <summary>The text with room between its lines, for a Text/Label with rich text on.</summary>
        public static string Paragraph(string text)
        {
            return string.IsNullOrEmpty(text) ? string.Empty : $"<line-height={LineHeight}>{text}</line-height>";
        }
    }
}
