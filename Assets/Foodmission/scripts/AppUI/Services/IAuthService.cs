using System;
using System.Threading.Tasks;

namespace eu.foodmission.platform
{
    public interface IAuthService
    {
        event Action OnSessionExpired;
        Task<bool> CheckSessionAsync();
        Task<bool> RefreshAsync();
        Task<bool> HandleUnauthorizedAsync();
        /// <summary>
        /// Refreshes the access token when it expires within a minute and returns the Authorization header to send
        /// (null when nobody is signed in).
        /// </summary>
        Task<string> EnsureFreshTokenAsync();
        Task<(bool success, string userId, string error)> LoginAsync(string username, string password);
        Task<(bool success, string userId, string error, RegisterErrorReason errorReason)> RegisterAsync(
            string username,
            string email,
            string password,
            int yearOfBirth = 0,
            string country = null,
            string region = null,
            string zip = null);
        void Logout();
        Task<(bool success, string message)> RequestPasswordResetAsync(string email);
        Task<(bool success, ApiErrorResponse error)> UpdateProfileAsync(ProfileUpdateRequest request);
        Task SyncSettingsAsync();
        /// <summary>Loads the profile from the server into the store. False when it could not be loaded.</summary>
        Task<bool> RefreshProfileAsync();
        Task<(bool success, string error)> DeleteAccountAsync(bool deleteAll = false);
        Task<bool> CheckBasicProfileCompleteAsync();
        Task<(bool success, string jsonResponse, ApiErrorResponse error)> GetGamificationProfileAsync(int eventsLimit = 10, int walletEntriesLimit = 10);
        Task SyncGamificationAsync();
    }
}

