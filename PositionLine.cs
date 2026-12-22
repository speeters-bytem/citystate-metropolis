using UnityEngine;

namespace ClaudeBridge
{
    // One line at the top of the screen: the ground under the mouse, and the way the camera looks.
    // x grows towards the east and z towards the north, as in the commands
    public class PositionLine : MonoBehaviour
    {
        static readonly string[] Directions = { "north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west" };

        public BridgeMod.Settings settings;
        GUIStyle style;

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            if (!settings.showPosition || Metropolis_Camera._ == null || Raycaster.mainCamera == null || DataManager._ == null || DataManager._.operationActive) return;
            if (style == null) style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperCenter, fontStyle = FontStyle.Bold };
            style.fontSize = Mathf.Max(12, Screen.height / 60);

            float turn = Mathf.Repeat(Raycaster.mainCamera.transform.eulerAngles.y, 360);
            string text = "facing " + Directions[Mathf.RoundToInt(turn / 45) % 8];
            if (Raycaster.targetTerrain != null) text = "x " + Mathf.RoundToInt(Raycaster.hit.point.x) + ", z " + Mathf.RoundToInt(Raycaster.hit.point.z) + ", " + text;

            Rect place = new Rect(0, Screen.height * 0.08f, Screen.width, style.fontSize * 2);
            style.normal.textColor = Color.black;
            GUI.Label(new Rect(place.x + 1, place.y + 1, place.width, place.height), text, style);
            style.normal.textColor = Color.white;
            GUI.Label(place, text, style);
        }
    }
}
