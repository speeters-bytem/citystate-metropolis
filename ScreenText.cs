using UnityEngine;

namespace ClaudeBridge
{
    // What the mod writes on the screen: at the top the date, the ground under the mouse and the way the camera looks,
    // at the bottom a caption about the work. x grows towards the east and z towards the north, as in the commands
    public class ScreenText : MonoBehaviour
    {
        public const int MaxLength = 200;
        static readonly string[] Directions = { "north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west" };

        public BridgeMod.Settings settings;
        GUIStyle line, caption;
        string text;
        float until;

        // Without a time: long enough to read it calmly
        public void Show(string text, float seconds)
        {
            this.text = text;
            until = Time.unscaledTime + (seconds > 0 ? seconds : Mathf.Max(7, 3 + text.Length * 0.08f));
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || DataManager._ == null || DataManager._.operationActive) return;
            if (line == null)
            {
                line = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperCenter, fontStyle = FontStyle.Bold, richText = false };
                caption = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, richText = false, wordWrap = true };
                line.normal.textColor = caption.normal.textColor = Color.white;
            }
            string top = Top();
            if (top != "") DrawTop(top);
            if (settings.showCaptions && text != null && Time.unscaledTime < until) DrawCaption();
        }

        string Top()
        {
            string date = settings.showDate && World._ != null && DataUI._ != null && DataUI._.cityApproved ? Date(World._.totalMonths, World._.day) : "";
            if (!settings.showPosition || Metropolis_Camera._ == null || Raycaster.mainCamera == null) return date;
            float turn = Mathf.Repeat(Raycaster.mainCamera.transform.eulerAngles.y, 360);
            string position = "facing " + Directions[Mathf.RoundToInt(turn / 45) % 8];
            if (Raycaster.targetTerrain != null) position = "x " + Mathf.RoundToInt(Raycaster.hit.point.x) + ", z " + Mathf.RoundToInt(Raycaster.hit.point.z) + ", " + position;
            return date == "" ? position : date + "   |   " + position;
        }

        // The month since the start of the city and its day, the same numbers as in state.json
        public static string Date(int month, int day) => "Month " + month + ", day " + day;

        void DrawTop(string position)
        {
            line.fontSize = Mathf.Max(12, Screen.height / 60);
            Rect place = new Rect(0, Screen.height * 0.08f, Screen.width, line.fontSize * 2);
            line.normal.textColor = Color.black;
            GUI.Label(new Rect(place.x + 1, place.y + 1, place.width, place.height), position, line);
            line.normal.textColor = Color.white;
            GUI.Label(place, position, line);
        }

        void DrawCaption()
        {
            caption.fontSize = Mathf.Max(16, Screen.height / 36);
            float margin = caption.fontSize, widest = Screen.width * 0.55f;
            GUIContent content = new GUIContent(text);
            float width = Mathf.Min(widest, caption.CalcSize(content).x + 2), height = caption.CalcHeight(content, width);
            Rect place = new Rect((Screen.width - width) / 2, Screen.height * 0.8f - height, width, height);
            // Beside the guide window, on its widest side
            if (Guide.OnScreen() is Rect guide && guide.Overlaps(new Rect(place.x - margin, place.y - margin, width + 2 * margin, height + 2 * margin)))
            {
                bool left = guide.xMin > Screen.width - guide.xMax;
                float room = left ? guide.xMin : Screen.width - guide.xMax;
                if (room > Screen.width * 0.25f)
                {
                    width = Mathf.Min(width, room - 4 * margin);
                    height = caption.CalcHeight(content, width);
                    place = new Rect((left ? 0 : guide.xMax) + (room - width) / 2, Screen.height * 0.8f - height, width, height);
                }
            }
            Color before = GUI.color;
            GUI.color = new Color(0, 0, 0, 0.65f);
            GUI.DrawTexture(new Rect(place.x - margin, place.y - margin / 2, place.width + 2 * margin, place.height + margin), Texture2D.whiteTexture);
            GUI.color = before;
            GUI.Label(place, text, caption);
        }
    }
}
