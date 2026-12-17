using UnityEngine;

namespace NeonRush.Gameplay
{
    /// <summary>
    /// IMGUI HUD: score/distance/coins/speed, pause + mute buttons, and the
    /// Ready / Paused / Game Over panels. IMGUI keeps the project free of
    /// Canvas/prefab setup so it runs from an empty scene; layout scales
    /// with screen height so it stays readable on phones and desktop.
    /// </summary>
    public sealed class NeonRushHud : MonoBehaviour
    {
        private NeonRushGame _game;
        private SoundSynth _sound;
        private GUIStyle _title;
        private GUIStyle _big;
        private GUIStyle _label;
        private GUIStyle _small;
        private GUIStyle _button;
        private GUIStyle _flash;

        public void Bind(NeonRushGame game, SoundSynth sound)
        {
            _game = game;
            _sound = sound;
        }

        private void EnsureStyles()
        {
            if (_title != null) return;
            _title = Style(52, FontStyle.Bold, new Color(0f, 0.92f, 1f), TextAnchor.MiddleCenter);
            _big = Style(34, FontStyle.Bold, Color.white, TextAnchor.MiddleLeft);
            _label = Style(21, FontStyle.Bold, Color.white, TextAnchor.MiddleLeft);
            _small = Style(16, FontStyle.Normal, new Color(0.82f, 0.85f, 1f), TextAnchor.MiddleCenter);
            _button = Style(22, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
            _flash = Style(26, FontStyle.Bold, new Color(1f, 0.85f, 0.2f), TextAnchor.MiddleCenter);
        }

        private static GUIStyle Style(int size, FontStyle fontStyle, Color color, TextAnchor anchor)
        {
            return new GUIStyle(GUI.skin.label)
            {
                fontSize = size,
                fontStyle = fontStyle,
                alignment = anchor,
                normal = { textColor = color },
            };
        }

        private void OnGUI()
        {
            if (_game == null) return;
            EnsureStyles();
            float scale = Mathf.Clamp(Screen.height / 800f, 0.7f, 1.6f);
            _title.fontSize = (int)(52 * scale);
            _big.fontSize = (int)(34 * scale);
            _label.fontSize = (int)(21 * scale);
            _small.fontSize = (int)(16 * scale);
            _button.fontSize = (int)(22 * scale);
            _flash.fontSize = (int)(26 * scale);

            DrawTopBar(scale);
            DrawNearMissFlash(scale);

            switch (_game.State)
            {
                case GameState.Ready:
                    DrawPanel(scale, "NEON RUSH 3D",
                              "Dodge barriers, jump hurdles, slide under gates.\n" +
                              "Grab coins and thread barriers for near-miss bonuses.",
                              "START RUN", _game.StartRun);
                    break;
                case GameState.Paused:
                    DrawPanel(scale, "PAUSED",
                              "Score " + _game.Score.Score + "   •   " +
                              (int)_game.Score.DistanceMetres + " m",
                              "RESUME", _game.TogglePause);
                    break;
                case GameState.GameOver:
                    DrawPanel(scale, "GAME OVER",
                              "Score " + _game.Score.Score +
                              "   •   Best " + _game.BestScore + "\n" +
                              (int)_game.Score.DistanceMetres + " m   •   " +
                              _game.Score.Coins + " coins   •   " +
                              _game.Score.NearMisses + " near misses",
                              "RUN AGAIN", _game.StartRun);
                    break;
            }

            GUI.Label(new Rect(0f, Screen.height - 34f * scale, Screen.width, 28f * scale),
                      "← → / A D  lanes    ↑ / W / Space  jump    ↓ / S  slide    " +
                      "swipe on touch    P  pause    M  mute",
                      _small);
        }

        private void DrawTopBar(float scale)
        {
            float pad = 16f * scale;
            GUI.Label(new Rect(pad, pad * 0.6f, 420f * scale, 44f * scale),
                      _game.Score.Score.ToString(), _big);
            GUI.Label(new Rect(pad, pad * 0.6f + 42f * scale, 520f * scale, 30f * scale),
                      (int)_game.Score.DistanceMetres + " m   •   " +
                      _game.Score.Coins + " coins   •   " +
                      _game.CurrentSpeed.ToString("0") + " m/s   •   best " + _game.BestScore,
                      _label);

            float buttonW = 104f * scale;
            float buttonH = 44f * scale;
            if (_game.State == GameState.Running || _game.State == GameState.Paused)
            {
                if (GUI.Button(new Rect(Screen.width - buttonW - pad, pad, buttonW, buttonH),
                               _game.State == GameState.Paused ? "Resume" : "Pause", _button))
                {
                    _game.TogglePause();
                }
            }
            if (GUI.Button(new Rect(Screen.width - buttonW * 2f - pad * 1.6f, pad, buttonW, buttonH),
                           _sound != null && _sound.Muted ? "Unmute" : "Mute", _button))
            {
                if (_sound != null) _sound.ToggleMute();
            }
        }

        private void DrawNearMissFlash(float scale)
        {
            float age = Time.time - _game.NearMissFlashTime;
            if (age < 0f || age > 0.95f) return;
            Color previous = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, 1f - age / 0.95f);
            GUI.Label(new Rect(0f, Screen.height * 0.24f, Screen.width, 40f * scale),
                      "+50  NEAR MISS", _flash);
            GUI.color = previous;
        }

        private void DrawPanel(float scale, string title, string body,
                               string buttonText, System.Action onButton)
        {
            float width = Mathf.Min(Screen.width * 0.86f, 560f * scale);
            float height = 300f * scale;
            var rect = new Rect((Screen.width - width) / 2f,
                                (Screen.height - height) / 2f, width, height);
            GUI.Box(rect, GUIContent.none);
            GUI.Label(new Rect(rect.x, rect.y + 22f * scale, width, 62f * scale), title, _title);
            GUI.Label(new Rect(rect.x + 18f * scale, rect.y + 96f * scale,
                               width - 36f * scale, 86f * scale), body, _small);
            float buttonW = 220f * scale;
            if (GUI.Button(new Rect(rect.x + (width - buttonW) / 2f,
                                    rect.y + height - 76f * scale, buttonW, 52f * scale),
                           buttonText, _button))
            {
                onButton();
            }
            GUI.Label(new Rect(rect.x, rect.y + height - 24f * scale, width, 20f * scale),
                      "seed " + _game.Seed, _small);
        }
    }
}
