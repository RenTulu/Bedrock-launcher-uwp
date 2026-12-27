using System;
using Windows.Security.Credentials;

namespace BedrockLauncher.Services
{
    public static class CredentialStore
    {
        private const string Resource = "BedrockLauncherXbox.MicrosoftRefreshToken";
        private const string UserName = "default";

        public static void SaveRefreshToken(string refreshToken)
        {
            if (string.IsNullOrWhiteSpace(refreshToken))
            {
                return;
            }

            var vault = new PasswordVault();
            ClearRefreshToken();
            vault.Add(new PasswordCredential(Resource, UserName, refreshToken));
        }

        public static string LoadRefreshToken()
        {
            try
            {
                var vault = new PasswordVault();
                var credential = vault.Retrieve(Resource, UserName);
                credential.RetrievePassword();
                return credential.Password;
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static void ClearRefreshToken()
        {
            try
            {
                var vault = new PasswordVault();
                var credential = vault.Retrieve(Resource, UserName);
                vault.Remove(credential);
            }
            catch (Exception)
            {
            }
        }
    }
}
