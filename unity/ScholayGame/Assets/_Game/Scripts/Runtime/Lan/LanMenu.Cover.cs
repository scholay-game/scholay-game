using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace ScholayGame
{
    /// 主页的封面：四人行走背影的循环视频（主创 12-20 选 B 色）。The still underneath is the video's first frame, so nothing
    /// shows while the player gets ready, or where it cannot play at all. It runs on the home page only.
    public sealed partial class LanMenu
    {
        const string CoverStill = "menu-cover", CoverClip = "Menu/menu-cover";   // the still in Resources/Sprites, the loop in Resources/Menu
        VideoPlayer cover;
        RenderTexture coverFrame;
        RawImage coverView;

        /// The picture behind the home page, zoomed so that all four stand clear of the panel on the left.
        void DrawCover(RectTransform root, Image still)
        {
            still.sprite = GameSprites.Get(CoverStill);
            still.color = still.sprite ? Color.white : Ink;
            if (!still.sprite) return;
            still.gameObject.AddComponent<CoverFit>();
            var film = Box(still.transform, "封面视频", 0, 0, 1, 1);
            Stretch(film);
            coverView = film.gameObject.AddComponent<RawImage>();
            coverView.raycastTarget = false;
            coverView.enabled = false;
            StartCover();
            ShowCover();
        }

        void StartCover()
        {
            if (cover || Application.isBatchMode) return;
            var clip = Resources.Load<VideoClip>(CoverClip);
            if (!clip) return;
            coverFrame = new RenderTexture((int)clip.width, (int)clip.height, 0) { name = "Menu cover" };
            cover = gameObject.AddComponent<VideoPlayer>();
            cover.playOnAwake = false;
            cover.source = VideoSource.VideoClip;
            cover.clip = clip;
            cover.isLooping = true;
            cover.audioOutputMode = VideoAudioOutputMode.None;
            cover.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;   // a paused run left behind must not freeze it
            cover.renderMode = VideoRenderMode.RenderTexture;
            cover.targetTexture = coverFrame;
            cover.sendFrameReadyEvents = true;
            cover.frameReady += CoverReady;
            cover.errorReceived += CoverFailed;
            cover.Play();
        }

        // the first picture is in the texture: from here the film covers the still
        void CoverReady(VideoPlayer player, long frame)
        {
            player.sendFrameReadyEvents = false;
            player.frameReady -= CoverReady;
            coverReady = true;
            ShowCover();
        }
        bool coverReady;

        void CoverFailed(VideoPlayer player, string message)
        {
            Debug.Log("[Menu] the cover stays a still: " + message);
            StopCover();
        }

        void ShowCover()
        {
            if (!coverView) return;
            coverView.texture = coverFrame;
            coverView.enabled = coverReady && coverFrame;
        }

        /// Off the home page: stop, and give the decoder, the texture and the clip back.
        void StopCover()
        {
            if (coverView) { coverView.enabled = false; coverView.texture = null; }
            coverReady = false;
            if (cover)
            {
                var clip = cover.clip;
                cover.Stop();
                cover.targetTexture = null;
                cover.clip = null;
                Destroy(cover);
                cover = null;
                if (clip) Resources.UnloadAsset(clip);
            }
            if (coverFrame) { coverFrame.Release(); Destroy(coverFrame); coverFrame = null; }
        }
    }

    /// Sizes the cover against the canvas: the four stay whole and right of the menu on any screen.
    internal sealed class CoverFit : MonoBehaviour
    {
        const float Aspect = 1376f / 768;
        const float RightOfAll = .72f, FeetAt = .68f;   // the last hero's right edge and everyone's feet, in the picture
        Vector2 fitted;

        void OnEnable() => Fit();
        void LateUpdate() => Fit();

        void Fit()
        {
            var t = (RectTransform)transform;
            var screen = ((RectTransform)t.parent).rect.size;
            if (screen == fitted || screen.y <= 0) return;
            fitted = screen;
            // zoomed in so they clear the panel, never so far that the last one leaves the screen
            float width = Mathf.Max(Mathf.Min(screen.y * 2.15f, screen.x / RightOfAll), screen.x, screen.y * Aspect);
            float height = width / Aspect;
            float lift = Mathf.Clamp(height * FeetAt - screen.y * .96f, 0, height - screen.y);   // a very wide screen: keep the feet
            t.anchorMin = t.anchorMax = t.pivot = new Vector2(0, 1);
            t.sizeDelta = new Vector2(width, height);
            t.anchoredPosition = new Vector2(0, lift);
        }
    }
}
