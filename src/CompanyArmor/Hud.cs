using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CompanyArmorMod
{
    /// <summary>Under your health: what you wear and how worn your armor is ("STEEL PLATE 72%"), in the game's terminal font
    /// and the orange (lethal-company/STYLEBOOK.md). Tips use the game's own pop-up.</summary>
    internal static class Hud
    {
        public const string Header = "Company Armor";
        /// <summary>The vanilla scrap whose drop sound plays when armor breaks.</summary>
        const string BreakSoundItem = "Metal sheet";
        /// <summary>How long the line stays white after a blocked hit, and how often the line is rewritten, in seconds.</summary>
        const float FlashSeconds = 0.6f, RefreshSeconds = 0.2f;
        static readonly Color Orange = new Color(1f, 0.42f, 0f, 1f);
        static GameObject canvasGo;
        static TextMeshProUGUI text;
        static TMP_FontAsset font;
        static float next, flashUntil;
        /// <summary>The last tip and HUD line shown: the self-test reads them.</summary>
        internal static string LastTip, LastLine;

        public static void Tip(string body)
        {
            LastTip = body;
            HUDManager.Instance?.DisplayTip(Header, body, false, false, "");
        }

        /// <summary>A hit was blocked: the line flashes white and is rewritten at once with the new wear.</summary>
        public static void Blocked() { flashUntil = Time.time + FlashSeconds; next = 0f; }

        public static void Broke(ArmorDef d)
        {
            Tip($"Your {d?.Name ?? "armor"} broke.");
            var me = StartOfRound.Instance?.localPlayerController;
            var clip = StartOfRound.Instance?.allItemsList?.itemsList?.FirstOrDefault(i => i != null && i.itemName == BreakSoundItem)?.dropSFX;
            if (me != null && clip != null) me.itemAudio?.PlayOneShot(clip, 1f);
        }

        public static void Tick()
        {
            var me = StartOfRound.Instance?.localPlayerController;
            bool show = Plugin.On && Plugin.ShowHud.Value && me != null && !me.isPlayerDead && !me.inTerminalMenu && !Worn.Me.Empty
                && HUDManager.Instance != null && HUDManager.Instance.HUDContainer != null && HUDManager.Instance.HUDContainer.activeInHierarchy;
            if (!show) { if (canvasGo != null) canvasGo.SetActive(false); LastLine = null; return; }
            if (Time.time < next) return;
            next = Time.time + RefreshSeconds;
            Ensure();
            canvasGo.SetActive(true);
            if (font == null) font = Object.FindObjectOfType<Terminal>()?.screenText?.textComponent?.font
                ?? Resources.FindObjectsOfTypeAll<Terminal>().Select(t => t?.screenText?.textComponent?.font).FirstOrDefault(f => f != null);
            if (font != null && text.font != font) text.font = font;
            var a = Defs.TierOf(Worn.Me.Tier);
            var lines = new List<string>();
            if (Worn.Me.Tier > 0 && a != null)
                lines.Add($"{a.Name.ToUpperInvariant()} {Mathf.CeilToInt(100f * Worn.Me.Wear / Mathf.Max(1, a.MaxWear))}%");
            var pieces = Defs.Pieces.Where(d => (Worn.Me.Pieces & d.Piece) != 0).Select(d => d.Name.ToUpperInvariant()).ToList();
            if (pieces.Count > 0) lines.Add($"<size=15>{string.Join(" · ", pieces)}</size>");
            LastLine = string.Join("\n", lines);
            text.text = LastLine;
            text.color = Time.time < flashUntil ? Color.white : Orange;
        }

        static void Ensure()
        {
            if (canvasGo != null) return;
            canvasGo = new GameObject("CompanyArmor.Hud");
            Object.DontDestroyOnLoad(canvasGo);
            var canvas = canvasGo.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 89;
            var scaler = canvasGo.AddComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080);
            var go = new GameObject("Line", typeof(RectTransform));
            go.transform.SetParent(canvasGo.transform, false);
            text = go.AddComponent<TextMeshProUGUI>();
            text.fontSize = 20; text.color = Orange; text.raycastTarget = false;
            text.enableWordWrapping = false; text.overflowMode = TextOverflowModes.Overflow;
            text.alignment = TextAlignmentOptions.TopLeft;
            // top left, right of the game's health figure (below it are the weight and Company R&D's effects list)
            var rt = text.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f); rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(430f, -245f); rt.sizeDelta = new Vector2(520f, 60f);
        }
    }
}
