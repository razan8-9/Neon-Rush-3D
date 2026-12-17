using UnityEngine;

namespace NeonRush.Gameplay
{
    /// <summary>
    /// Entry point. The whole scene (camera, lighting, track, player, HUD)
    /// is built in code, so the game runs from a completely empty scene —
    /// press Play in any scene and Neon Rush starts. No prefabs, no fragile
    /// scene YAML to keep in sync with the scripts.
    /// </summary>
    public static class NeonRushBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (Object.FindObjectOfType<NeonRushGame>() != null) return;
            var root = new GameObject("Neon Rush");
            root.AddComponent<NeonRushGame>();
        }
    }
}
