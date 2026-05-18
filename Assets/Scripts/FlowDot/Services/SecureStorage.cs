using UnityEngine;

namespace FlowDot.VR.Services
{
    /// <summary>
    /// Cross-platform key/value storage abstraction.
    ///
    /// Phase 1 MVP: PlayerPrefs everywhere. This is NOT secure on Android (it
    /// writes to /data/data/{pkg}/shared_prefs/{pkg}.v2.playerprefs.xml in
    /// plaintext). It's chosen as the MVP starting point because it requires
    /// zero native code and lets us focus on the auth + OAuth wiring.
    ///
    /// Phase 1.5 (deferred): swap the Android backend to JNI calls into
    /// androidx.security.crypto.EncryptedSharedPreferences. The interface
    /// here doesn't change — only the implementation underneath.
    /// </summary>
    public static class SecureStorage
    {
        public static void Set(string key, string value)
        {
            PlayerPrefs.SetString(key, value ?? string.Empty);
            PlayerPrefs.Save();
        }

        public static string Get(string key, string fallback = null)
        {
            return PlayerPrefs.HasKey(key) ? PlayerPrefs.GetString(key) : fallback;
        }

        public static void Delete(string key)
        {
            if (PlayerPrefs.HasKey(key))
            {
                PlayerPrefs.DeleteKey(key);
                PlayerPrefs.Save();
            }
        }

        public static bool Has(string key) => PlayerPrefs.HasKey(key);
    }
}
