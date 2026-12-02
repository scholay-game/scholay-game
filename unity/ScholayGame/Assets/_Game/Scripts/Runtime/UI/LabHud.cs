using UnityEngine;
using UnityEngine.UI;

namespace ScholayGame
{
    /// Controls hint for the weapon lab.
    public class LabHud : MonoBehaviour
    {

        void Start()
        {
            var font = (UiSkin.GameFont ? UiSkin.GameFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
            var go = new GameObject("Info", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            var info = go.AddComponent<Text>();
            info.font = font; info.fontSize = 26; info.color = new Color32(237, 243, 218, 255);
            info.horizontalOverflow = HorizontalWrapMode.Overflow;
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 0);
            rt.anchoredPosition = new Vector2(40, 30);
            rt.sizeDelta = new Vector2(1400, 40);
            info.text = "A / D 左右走    W / S 上下走纵深    J 开火（按住连发）    R 换弹        手柄：左摇杆 · X 开火 · Y 换弹";
        }

    }
}
