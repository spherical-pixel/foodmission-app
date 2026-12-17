using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

using NUnit.Framework;

namespace eu.foodmission.platform.Tests
{
    /// <summary>Texts of the check-in day questions and the named missing-days nudge (spec 2026-10-27), in 9 languages.</summary>
    [TestFixture]
    public class CheckInDayQuestionLocalizationTests
    {
        private static readonly string[] Keys =
        {
            "MISSION_QDAY_NONE", "MISSION_QDAY_FIFO", "MISSION_CHECKIN_Q_DAY", "MISSION_CHECKIN_DAY_REQUIRED_HINT", "MISSION_CHECKIN_DAY_NOTHING_LEFT",
            "MISSION_NUDGE_MISSING_DAYS_FOR", "MISSION_NUDGE_MISSING_DAYS_FOR_MANY", "MISSION_SECURED_MESSAGE", "MISSION_SECURED_CHECKIN",
            // Simplified check-in (spec 2026-12-10)
            "MISSION_QDAY_COUNTERS", "MISSION_QDAY_MEAT_COUNT", "MISSION_QDAY_FIBRE_BREAKFAST", "MISSION_QDAY_FIBRE_MAIN_MEALS",
            "MISSION_QDAY_NOTHING_TO_ADD", "MISSION_HINT_FULL_PLATE_SAVED", "MISSION_CHECKIN_CATCH_UP_Q", "MISSION_CHECKIN_CATCH_UP",
            "MISSION_CHECKIN_CHANGE_ANSWERS", "MISSION_HINT_FIBRE_DAY_LOST", "MISSION_HINT_DAY_MEALS_LOGGED", "MISSION_HINT_DAY_MEALS_LOGGED_NO", "MISSION_CHECKIN_MISSION", "MISSION_CHECKIN_MISSIONS"
        };

        private static IEnumerable<string> AllKeys() =>
            Keys.Concat(MissionInteractionCatalog.Entries.Values
                .SelectMany(i => i.Steps)
                .Where(s => s.Type == MissionStepType.DayQuestion)
                .SelectMany(s => s.OptionLabelKeys().Prepend(s.PromptKey)))
                .Distinct();

        [Test]
        public void AllDayQuestionKeys_HaveNineNonEmptyTranslations()
        {
            Dictionary<string, string[]> csv = UiCsv.Read();
            var problems = new List<string>();
            foreach (string key in AllKeys())
            {
                if (!csv.TryGetValue(key, out string[] row) || row.Length < 11)
                {
                    problems.Add(key + ": missing");
                    continue;
                }
                for (int lang = 2; lang < 11; lang++)
                {
                    if (string.IsNullOrWhiteSpace(row[lang]))
                    {
                        problems.Add($"{key}: empty column {lang}");
                    }
                }
            }
            Assert.IsEmpty(problems, string.Join("\n", problems));
        }

        [Test]
        public void Placeholders_MatchEnglishInEveryLanguage()
        {
            Dictionary<string, string[]> csv = UiCsv.Read();
            var problems = new List<string>();
            foreach (string key in AllKeys().Where(csv.ContainsKey))
            {
                string[] row = csv[key];
                var english = Regex.Matches(row[2], @"\{\d\}").Select(m => m.Value).OrderBy(v => v).ToList();
                for (int lang = 3; lang < row.Length && lang < 11; lang++)
                {
                    var translated = Regex.Matches(row[lang], @"\{\d\}").Select(m => m.Value).OrderBy(v => v).ToList();
                    if (!english.SequenceEqual(translated))
                    {
                        problems.Add($"{key}: column {lang}");
                    }
                }
            }
            Assert.IsEmpty(problems, string.Join("\n", problems));
        }
    }

    internal static class DayQuestionStepKeys
    {
        /// <summary>Label keys of the step's chips.</summary>
        public static IEnumerable<string> OptionLabelKeys(this MissionReportStep step) => step.Options.Select(o => o.LabelKey);
    }
}
