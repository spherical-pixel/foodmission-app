using System.Globalization;

using NUnit.Framework;

using UnityEditor;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;

namespace eu.foodmission.platform.Tests
{
    [TestFixture]
    public class CheckInCatchUpLocalizationTests
    {
        private const string Key = "MISSION_CHECKIN_CATCH_UP_Q";

        // Plural forms follow the CLDR rules of each language; pl/sl have 4 forms
        [TestCase("en", 1, "There is 1 day you haven't told me about. Shall we fill in the gaps?")]
        [TestCase("en", 3, "There are 3 days you haven't told me about. Shall we fill in the gaps?")]
        [TestCase("es", 1, "Te falta 1 día por contarme. ¿Lo completamos?")]
        [TestCase("es", 2, "Te faltan 2 días por contarme. ¿Lo completamos?")]
        [TestCase("pl", 1, "Został 1 dzień, o którym jeszcze nic nie wiem. Uzupełnimy to?")]
        [TestCase("pl", 3, "Zostały 3 dni, o których jeszcze nic nie wiem. Uzupełnimy to?")]
        [TestCase("pl", 5, "Zostało 5 dni, o których jeszcze nic nie wiem. Uzupełnimy to?")]
        [TestCase("sl", 1, "Manjka še 1 dan. Ga dopolniva?")]
        [TestCase("sl", 2, "Manjkata še 2 dneva. Ju dopolniva?")]
        [TestCase("sl", 3, "Manjkajo še 3 dnevi. Jih dopolniva?")]
        [TestCase("sl", 5, "Manjka še 5 dni. Jih dopolniva?")]
        public void CatchUp_FormatsTheCount(string code, int count, string expected)
        {
            StringTableEntry entry = LoadEntry(code);

            string text = LocalizationSettings.StringDatabase.SmartFormatter.Format(new CultureInfo(code), entry.Value, count);

            Assert.AreEqual(expected, text);
        }

        [TestCase("en")]
        [TestCase("nl")]
        [TestCase("de")]
        [TestCase("el")]
        [TestCase("it")]
        [TestCase("no")]
        [TestCase("pl")]
        [TestCase("sl")]
        [TestCase("es")]
        public void CatchUp_IsSmartInEveryLanguage(string code)
        {
            Assert.IsTrue(LoadEntry(code).IsSmart, $"{Key} must be Smart in UI_{code}");
        }

        private static StringTableEntry LoadEntry(string code)
        {
            var table = AssetDatabase.LoadAssetAtPath<StringTable>($"Assets/Foodmission/localization/UI_{code}.asset");
            Assert.IsNotNull(table, $"UI_{code} table not found");
            StringTableEntry entry = table.GetEntry(Key);
            Assert.IsNotNull(entry, $"{Key} missing in UI_{code}");
            return entry;
        }
    }
}
