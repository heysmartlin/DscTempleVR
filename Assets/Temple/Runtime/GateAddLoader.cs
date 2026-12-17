// 主场景 Temple 启动后把附加场景 unitylatest（鸡鸭/公鸡/家具/小道具/实地模式，以后新加的也都放这里）叠加载入（不改 Temple.unity 本体）。
using UnityEngine;
using UnityEngine.SceneManagement;

public static class GateAddLoader
{
    public const string AddScene = "unitylatest";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (SceneManager.GetActiveScene().name != "Temple") return;
        if (SceneManager.GetSceneByName(AddScene).isLoaded) return;
        var t = DscLaunch.Test;
        if (t != null && t.Contains("nogate")) { Debug.Log("DSC_GATEADD skipped (test nogate)"); return; }
        if (!Application.CanStreamedLevelBeLoaded(AddScene)) { Debug.Log("DSC_GATEADD missing"); return; }
        SceneManager.LoadScene(AddScene, LoadSceneMode.Additive);
        Debug.Log("DSC_GATEADD load");
    }
}
