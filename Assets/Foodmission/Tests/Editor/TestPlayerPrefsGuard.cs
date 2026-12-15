using System.Collections.Generic;

using NUnit.Framework;

using UnityEngine;

namespace eu.foodmission.platform.Tests
{
    /// <summary>
    /// Some tests write the real PlayerPrefs of the Editor: the session and avatar saved there are put back after the run,
    /// so running the tests doesn't log the developer out.
    /// </summary>
    [SetUpFixture]
    public class TestPlayerPrefsGuard
    {
        private static readonly string[] StringKeys = { "FM_" + StoreService.APP_STATE_KEY, "AvatarConfig" };
        private const string HasAvatarKey = "HasAvatar";

        private readonly Dictionary<string, string> _saved = new();
        private int? _hasAvatar;

        [OneTimeSetUp]
        public void Save()
        {
            foreach (string key in StringKeys)
            {
                _saved[key] = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetString(key) : null;
            }
            _hasAvatar = PlayerPrefs.HasKey(HasAvatarKey) ? PlayerPrefs.GetInt(HasAvatarKey) : (int?)null;
        }

        [OneTimeTearDown]
        public void Restore()
        {
            foreach (KeyValuePair<string, string> entry in _saved)
            {
                if (entry.Value != null)
                {
                    PlayerPrefs.SetString(entry.Key, entry.Value);
                }
                else
                {
                    PlayerPrefs.DeleteKey(entry.Key);
                }
            }
            if (_hasAvatar.HasValue)
            {
                PlayerPrefs.SetInt(HasAvatarKey, _hasAvatar.Value);
            }
            else
            {
                PlayerPrefs.DeleteKey(HasAvatarKey);
            }
            PlayerPrefs.Save();
        }
    }
}
