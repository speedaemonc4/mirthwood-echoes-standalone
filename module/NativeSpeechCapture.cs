using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using HarmonyLib;
using TMPro;
using UnityEngine;
using _Mirthwood.Scripts.Demo.CharacterOverheadUI;
using _Mirthwood.Scripts.Demo.Combat;
using _Mirthwood.Scripts.Demo.Items;
using _Mirthwood.Scripts.Demo.Utils;
using _Mirthwood.Scripts.Runtime.Demo.Combat.CharacterControllers;
using _Mirthwood.Scripts.Runtime.Demo.Menus.Views;
using _Mirthwood.Scripts.Runtime.Demo.ScriptableObjects;

namespace Mirthwood.Echoes
{
    // Track native display events, never card selections, dialogue assets or the Echoes editor.
    internal static class NativeSpeechCapture
    {
        internal sealed class Display
        {
            internal TextMeshProUGUI Label;
            internal Character Speaker;
            internal Transform Anchor;
            internal string Source;
            internal Func<bool> Revealed;
            internal bool Offered, Retired;
            internal int Frame = Time.frameCount;
            internal CanvasGroup PendingBoard;
            bool bound;

            // The native completion delegate identifies this show even when a later
            // bark reuses the same label, speaker and exact words.
            internal void Finished() => Retired = true;

            internal void Cancel()
            {
                if(Retired) return;
                Retired = true;
                if(PendingBoard && Label && SameCaption()) PendingBoard.gameObject.SetActive(false);
            }

            bool AwaitingLayout => Anchor && !bound && (Frame == Time.frameCount ||
                Label.havePropertiesChanged || Label.textInfo.characterCount == 0);

            // World-space boards can rewrite the TMP source on first layout. Accept
            // that representation once, only for the original rendered words.
            // Track still retires every previous show, even for identical text.
            bool SameCaption()
            {
                var current = Label.text;
                if(bound || !Anchor || AwaitingLayout) return current == Source;
                if(current != Source)
                {
                    var expected = Label.richText ? Regex.Replace(Source, @"<[^<>]+>", "") : Source;
                    if(Plain(Label.GetParsedText()) != Plain(expected)) return false;
                    Source = current;
                }
                bound = true;
                return true;
            }

            static string Plain(string text) => (text ?? "").Replace("\r\n","\n").TrimEnd('\0','\u200b');

            internal bool Current() => !Retired && Label && Label.isActiveAndEnabled &&
                (ReferenceEquals(Speaker,null) || Speaker) && (AwaitingLayout || SameCaption());

            internal bool Visible() => Current() && (!Anchor || bound) &&
                OnScreen(Label) && (Revealed == null || Revealed());
        }

        static readonly List<Display> active = new List<Display>();
        static readonly Vector3[] corners = new Vector3[4];
        static Camera[] cameras = new Camera[4];
        internal static bool TracksBoards { get; private set; }

        internal static void Install(Harmony harmony)
        {
            harmony.CreateClassProcessor(typeof(Overhead)).Patch();
            TracksBoards = true;
            harmony.CreateClassProcessor(typeof(SleepStatus)).Patch();
            harmony.CreateClassProcessor(typeof(Portrait)).Patch();
            harmony.CreateClassProcessor(typeof(Subtitle)).Patch();
        }

        internal static void Reset()
        {
            foreach(var display in active) display.Retired = true;
            active.Clear();
        }

        static void Retire(TextMeshProUGUI label)
        {
            foreach(var display in active)
                if(display.Label == label) display.Retired = true;
        }

        static void Track(TextMeshProUGUI label, Character speaker, Transform anchor = null,
            Func<bool> revealed = null, Display occurrence = null)
        {
            if(!label) return;
            // Reusing the same label for identical words is a new occurrence.
            Retire(label);
            if(string.IsNullOrWhiteSpace(label.text)) return;
            var display = occurrence ?? new Display();
            display.Label = label;
            display.Speaker = speaker;
            display.Anchor = anchor;
            display.Source = label.text;
            display.Revealed = revealed;
            active.Add(display);
        }

        [HarmonyPatch(typeof(OverheadUIController), "ShowOverheadText", new[] { typeof(string), typeof(Action) })]
        static class Overhead
        {
            static void Postfix(OverheadUIController __instance, CharacterBase ___character,
                Action __1, CanvasGroup ___overheadTextCanvasGroup)
            {
                var speaker = ___character as Character;
                if(!speaker) speaker = __instance.GetComponentInParent<Character>();
                var resident = __1?.Target as Display;
                if(resident != null) resident.PendingBoard = ___overheadTextCanvasGroup;
                Track(__instance.OverheadText, speaker, __instance.transform, occurrence: resident);
            }
        }

        // The crib borrows a speech board to display a status message.
        [HarmonyPatch(typeof(Crib), "ShowSleepingMessage")]
        static class SleepStatus
        {
            static void Postfix(OverheadUIController ___overheadUIController)
            {
                if(___overheadUIController) Retire(___overheadUIController.OverheadText);
            }
        }

        [HarmonyPatch(typeof(DialogueView), "ShowDialogue")]
        static class Portrait
        {
            static void Postfix(DialogueView __instance, DialogueData __0)
            {
                if(!__0 || __0.name == "Online Player Marriage Proposal" || !__instance.typewriter) return;
                var animator = __instance.typewriter.TextAnimator;
                if(!animator) return;
                var label = animator.GetComponent<TextMeshProUGUI>();
                // Febucci sets the whole localized TMP source before revealing its characters.
                Track(label, __0.Character as Character, null, () =>
                    animator && animator.CharactersCount > 0 && animator.Characters[0].isVisible);
            }
        }

        [HarmonyPatch(typeof(Subtitles), "FadeTextIn")]
        static class Subtitle
        {
            static void Postfix(TextMeshProUGUI __0) => Track(__0, null);
        }

        static Camera BoardCamera(Canvas root, int layer)
        {
            // The canvas event camera can exclude the board layer. Project through
            // a live camera drawing that layer to the same display, never a texture.
            bool Draws(Camera camera) => camera && camera.isActiveAndEnabled &&
                camera.cameraType == CameraType.Game && !camera.targetTexture &&
                camera.targetDisplay == root.targetDisplay && (camera.cullingMask & (1 << layer)) != 0;

            var eye = root.worldCamera;
            if(Draws(eye)) return eye;
            int count = Camera.allCamerasCount;
            if(cameras.Length < count) cameras = new Camera[count];
            count = Camera.GetAllCameras(cameras);
            for(int i = 0; i < count; i++)
                if(Draws(cameras[i])) return cameras[i];
            return null;
        }

        static bool OnScreen(TextMeshProUGUI label)
        {
            var canvas = label.canvas;
            if(!canvas || !canvas.isActiveAndEnabled || label.color.a <= 0 || label.canvasRenderer.cull ||
                label.canvasRenderer.GetInheritedAlpha() <= 0 || label.maxVisibleCharacters <= 0) return false;
            var root = canvas.rootCanvas;
            Camera eye = null;
            if(root.renderMode == RenderMode.WorldSpace)
            {
                eye = BoardCamera(root,label.gameObject.layer);
                if(!eye) return false;
            }
            else if(root.renderMode == RenderMode.ScreenSpaceCamera) eye = root.worldCamera;
            label.rectTransform.GetWorldCorners(corners);
            float left = float.MaxValue, bottom = float.MaxValue, right = float.MinValue, top = float.MinValue;
            foreach(var corner in corners)
            {
                var pixel = eye ? eye.WorldToScreenPoint(corner) : corner;
                if(eye && (pixel.z < eye.nearClipPlane || pixel.z > eye.farClipPlane)) return false;
                left = Mathf.Min(left,pixel.x); right = Mathf.Max(right,pixel.x);
                bottom = Mathf.Min(bottom,pixel.y); top = Mathf.Max(top,pixel.y);
            }
            var screen = eye ? eye.pixelRect : new Rect(0,0,Screen.width,Screen.height);
            return right > left && top > bottom && screen.Overlaps(Rect.MinMaxRect(left,bottom,right,top));
        }

        static string Spoken(Display display)
        {
            var label = display.Label;
            var info = label.textInfo;
            var parsed = new StringBuilder(info.characterCount);
            for(int i = 0; i < info.characterCount; i++)
            {
                var glyph = info.characterInfo[i];
                // Echoes quest farewell fallback renders actions in italics on the native board.
                if(glyph.elementType == TMP_TextElementType.Sprite ||
                    (display.Anchor && (glyph.style & FontStyles.Italic) != 0)) continue;
                parsed.Append(glyph.character);
            }
            var text = parsed.ToString();
            if(string.IsNullOrWhiteSpace(text)) return null;
            foreach(var span in ActionNotation.Find(text).AsEnumerable().Reverse())
                parsed.Remove(span.Open,span.End - span.Open + 1);
            var line = parsed.ToString().Trim('\0','\u200b').Trim();
            return line.Any(char.IsLetterOrDigit) ? line : null;
        }

        internal static void Tick()
        {
            // Wait for TMP layout and native fades. Preserve event order for equidistant speakers.
            for(int i = 0; i < active.Count; i++)
            {
                var display = active[i];
                if(display.Frame == Time.frameCount) continue;
                if(!ReferenceEquals(display.PendingBoard,null))
                {
                    // A destroyed Unity group retains its managed reference but cannot finish its fade.
                    if(!display.PendingBoard) display.Retired = true;
                    continue;
                }
                if(!display.Current()) { display.Retired = true; continue; }
                if(!display.Visible())
                {
                    if(display.Offered) display.Retired = true;
                    continue;
                }
                if(display.Offered) continue;
                display.Offered = true;
                var line = Spoken(display);
                if(line != null) NativeSpeech.Offer(display.Speaker, line, display.Visible,
                    display.Speaker ? null : display.Anchor);
            }
            active.RemoveAll(display => display.Retired);
        }
    }
}
