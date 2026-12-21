using System;

namespace eu.foodmission.platform
{
    /// <summary>App-wide lifecycle events for the screens.</summary>
    public static class AppLifecycle
    {
        /// <summary>The app came back from the background with a valid session.</summary>
        public static event Action Resumed;

        public static void RaiseResumed() => Resumed?.Invoke();
    }
}
