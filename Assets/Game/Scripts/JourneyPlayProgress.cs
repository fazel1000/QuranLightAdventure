using UnityEngine;
using UnityEngine.SceneManagement;

public static class JourneyPlayProgress
{
    // Android may restore PlayerPrefs after reinstall. Updates keep the same first install time.
    private static string installation;
    public static string Key(Scene scene, string item)
    {
        if (installation == null) installation = InstallId();
        return "JourneyOfLight.Play.v1." + installation + "." + scene.name + "." + item;
    }

    private static string InstallId()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = unity.GetStatic<AndroidJavaObject>("currentActivity");
            using var manager = activity.Call<AndroidJavaObject>("getPackageManager");
            using var info = manager.Call<AndroidJavaObject>("getPackageInfo", Application.identifier, 0);
            return info.Get<long>("firstInstallTime").ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        catch (System.Exception ex) { Debug.LogWarning("Cannot read installation date: " + ex.Message); }
#endif
        return "local";
    }
}
