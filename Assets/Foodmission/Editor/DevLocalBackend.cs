using System;
using System.Diagnostics;
using System.IO;
using System.Text;

using UnityEngine;

namespace eu.foodmission.platform.Editor
{
    /// <summary>Shared by the Foodmission/Dev menus: the logged-in user of the Local environment and its scripts.</summary>
    internal static class DevLocalBackend
    {
        private const string ScriptsRelativePath = "_desarrollo/local-env";
        private const string LocalEnvironmentName = "Local";
        // advance-day.sh boots the Nest app context to re-score the rules (a few seconds)
        private const int ScriptTimeoutMs = 120000;

        /// <summary>False, with the reason in <paramref name="problem"/>, outside Local or without a logged-in user.</summary>
        public static bool TryGetUser(ILocalStorageService storage, out AppState state, out string problem)
        {
            state = null;
            problem = null;
            string environment = ApiConfig.Environments[ApiConfig.ActiveEnvironmentIndex].Name;
            if (environment != LocalEnvironmentName)
            {
                problem = $"The app points to '{environment}'. This only works on the local backend: switch the API environment to Local first.";
                return false;
            }

            state = storage.GetValue<AppState>(StoreService.APP_STATE_KEY, null);
            if (string.IsNullOrEmpty(state?.userId) || string.IsNullOrEmpty(state.userEmail))
            {
                problem = "No logged-in user with an email in the saved app state. Log in on the Local environment first.";
                return false;
            }
            return true;
        }

        /// <summary>Runs a script of _desarrollo/local-env. False when it is missing, fails or commits nothing.</summary>
        public static bool RunScript(string scriptName, string arguments, out string output)
        {
            string script = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? "", ScriptsRelativePath, scriptName);
            if (!File.Exists(script))
            {
                output = $"Script not found: {script}";
                return false;
            }

            var info = new ProcessStartInfo("/bin/bash", $"{Quote(script)} {arguments}")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(script) ?? ""
            };
            // The Editor does not inherit the login shell PATH: docker lives in one of these
            info.Environment["PATH"] = "/usr/local/bin:/opt/homebrew/bin:/Applications/Docker.app/Contents/Resources/bin:"
                + (Environment.GetEnvironmentVariable("PATH") ?? "/usr/bin:/bin");

            using (var process = Process.Start(info))
            {
                if (process == null)
                {
                    output = "Could not start bash.";
                    return false;
                }

                var stdout = new StringBuilder();
                var stderr = new StringBuilder();
                process.OutputDataReceived += (_, e) => { if (e.Data != null) { stdout.AppendLine(e.Data); } };
                process.ErrorDataReceived += (_, e) => { if (e.Data != null) { stderr.AppendLine(e.Data); } };
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();

                if (!process.WaitForExit(ScriptTimeoutMs))
                {
                    process.Kill();
                    output = $"Timed out after {ScriptTimeoutMs / 1000} s.";
                    return false;
                }
                process.WaitForExit();

                output = stdout.ToString() + stderr;
                // The script rolls back with exit 0 when the user does not exist
                return process.ExitCode == 0 && output.Contains("COMMIT");
            }
        }

        public static string Quote(string value) => "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

        public static string Tail(string text, int max = 1200) => text.Length <= max ? text : "…" + text.Substring(text.Length - max);
    }
}
