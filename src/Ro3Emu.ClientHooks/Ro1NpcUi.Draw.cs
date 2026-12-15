using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ro3Emu.ClientHooks
{
    /// <summary>The IMGUI drawing of the RO1 windows: a white page with a blue title bar, like the RO1 client's.</summary>
    internal static partial class Ro1NpcUi
    {
        private const float DialogW = 440, DialogTextH = 150, Row = 26, TitleH = 22, Pad = 8;
        private const float ShopW = 400, ShopH = 440, StorageW = 680, StorageH = 460;
        private const int MaxMenuRows = 8;

        private static readonly List<Rect> Drawn = new List<Rect>();
        private static GUIStyle _title, _body, _label, _right, _center, _button;
        private static Texture2D _page, _bar;
        private static Vector2 _textScroll, _menuScroll, _shopScroll, _storeScroll, _bagScroll;
        private static bool _scrollToEnd;
        private static float _scale = 1f;

        /// <summary>The screen rectangles drawn this frame (for the click blocker), in pixels from the top left.</summary>
        internal static IReadOnlyList<Rect> DrawnRects => Drawn;

        internal static void DrawGui()
        {
            if (Event.current.type == EventType.Layout) Drawn.Clear();
            EnsureStyles();
            _scale = Mathf.Max(1f, Screen.height / 900f);
            var matrix = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(_scale, _scale, 1f));
            try
            {
                float vw = Screen.width / _scale, vh = Screen.height / _scale;
                if (_dialog != null) DrawDialog(vw, vh);
                if (_shop != null) DrawShop(vw);
                if (_storage != null) DrawStorage(vw);
                DrawToast(vw, vh);
            }
            finally { GUI.matrix = matrix; }
        }

        private static Rect Frame(Rect r, string title)
        {
            if (Event.current.type == EventType.Layout)
                Drawn.Add(new Rect(r.x * _scale, r.y * _scale, r.width * _scale, r.height * _scale));
            GUI.DrawTexture(r, _page);
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, TitleH), _bar);
            GUI.Label(new Rect(r.x + Pad, r.y, r.width - 2 * Pad, TitleH), title ?? "", _title);
            return new Rect(r.x + Pad, r.y + TitleH + Pad, r.width - 2 * Pad, r.height - TitleH - 2 * Pad);
        }

        // ---- Dialog ----

        private static void DrawDialog(float vw, float vh)
        {
            var options = _dialog.MenuOptions;
            bool menu = _dialog.DialogMode == HybridNpcProtocol.DialogModeMenu;
            float menuH = menu ? Math.Min(options.Count, MaxMenuRows) * Row + Row : 0;
            float inputH = Typing ? Row + 4 : 0;
            float h = TitleH + 2 * Pad + DialogTextH + Pad + menuH + inputH + Row;
            var inner = Frame(new Rect((vw - DialogW) / 2, vh * 0.18f, DialogW, h), _dialog.Title);
            DrawDialogText(new Rect(inner.x, inner.y, inner.width, DialogTextH));
            float y = inner.y + DialogTextH + Pad;
            bool enabled = GUI.enabled;
            GUI.enabled = !Busy;
            if (menu) { DrawMenu(new Rect(inner.x, y, inner.width, menuH), options); y += menuH; }
            if (Typing) { DrawInput(new Rect(inner.x, y, inner.width, Row)); y += inputH; }
            DrawDialogButtons(new Rect(inner.x, y, inner.width, Row - 4));
            GUI.enabled = enabled;
        }

        private static void DrawDialogText(Rect r)
        {
            var content = new GUIContent(_dialog.BodyRichText ?? "");
            float textH = Math.Max(r.height - 4, _body.CalcHeight(content, r.width - 20));
            if (_scrollToEnd && Event.current.type == EventType.Repaint) { _textScroll.y = textH; _scrollToEnd = false; }
            _textScroll = GUI.BeginScrollView(r, _textScroll, new Rect(0, 0, r.width - 20, textH));
            GUI.Label(new Rect(0, 0, r.width - 20, textH), content, _body);
            GUI.EndScrollView();
        }

        /// <summary>One button per option, sending its own 1-based index (empty options keep their slot, not drawn).</summary>
        private static void DrawMenu(Rect r, IReadOnlyList<NpcMenuOption> options)
        {
            var listRect = new Rect(r.x, r.y, r.width, r.height - Row);
            _menuScroll = GUI.BeginScrollView(listRect, _menuScroll, new Rect(0, 0, r.width - 20, options.Count * Row));
            float y = 0;
            foreach (var option in options)
            {
                if (string.IsNullOrEmpty(option.Label)) continue;
                if (GUI.Button(new Rect(0, y, r.width - 20, Row - 3), HybridNpcProtocol.ConvertRo1ColorTags(option.Label), _button)) DialogMenu(option.Index);
                y += Row;
            }
            GUI.EndScrollView();
            if (GUI.Button(new Rect(r.x + r.width - 90, r.y + r.height - Row + 2, 90, Row - 4), "Cancel")) DialogMenu(HybridNpcProtocol.MenuCancelChoice);
        }

        private static void DrawInput(Rect r)
        {
            bool number = _dialog.DialogMode == HybridNpcProtocol.DialogModeInputInt;
            GUI.Label(new Rect(r.x, r.y, 70, r.height), number ? "Number:" : "Text:", _label);
            var box = new Rect(r.x + 72, r.y, r.width - 72, r.height - 2);
            if (FieldReady) { GUI.Box(box, ""); GUI.Label(new Rect(box.x + 4, box.y, box.width - 8, box.height), _input + Caret(), _label); return; }
            GUI.SetNextControlName("ro1npc_input");
            _input = GUI.TextField(box, _input ?? "", number ? 11 : HybridNpcProtocol.MaxInputStringBytes);
            if (GUI.GetNameOfFocusedControl() != "ro1npc_input") GUI.FocusControl("ro1npc_input");
        }

        private static string Caret() => (int)(Time.unscaledTime * 2) % 2 == 0 ? "|" : "";

        private static void DrawDialogButtons(Rect r)
        {
            var right = new Rect(r.x + r.width - 90, r.y, 90, r.height);
            switch (_dialog.DialogMode)
            {
                case HybridNpcProtocol.DialogModeNext:
                    if (GUI.Button(right, "Next")) DialogNext();
                    break;
                case HybridNpcProtocol.DialogModeClose:
                    if (GUI.Button(right, "Close")) DialogClose();
                    break;
                case HybridNpcProtocol.DialogModeInputInt:
                case HybridNpcProtocol.DialogModeInputStr:
                    if (GUI.Button(right, "OK")) SubmitInput();
                    if (GUI.Button(new Rect(right.x - 96, r.y, 90, r.height), "Cancel")) DialogClose();
                    break;
            }
        }

        // ---- Toast ----

        private static void DrawToast(float vw, float vh)
        {
            if (_toast == null) return;
            if (Time.unscaledTime > _toastUntil) { _toast = null; return; }
            var r = new Rect((vw - 360) / 2, vh * 0.12f, 360, 34);
            GUI.DrawTexture(r, _bar);
            GUI.Label(new Rect(r.x + Pad, r.y, r.width - 2 * Pad, r.height), _toast, _title);
        }

        private static void EnsureStyles()
        {
            if (_title != null && _page != null) return;
            _page = Solid(new Color(0.98f, 0.98f, 0.96f, 0.97f));
            _bar = Solid(new Color(0.27f, 0.4f, 0.68f, 0.97f));
            _title = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, richText = true };
            _title.normal.textColor = Color.white;
            _body = new GUIStyle(GUI.skin.label) { wordWrap = true, richText = true, fontSize = 14, alignment = TextAnchor.UpperLeft };
            _body.normal.textColor = new Color(0.08f, 0.08f, 0.08f);
            _label = new GUIStyle(_body) { wordWrap = false, alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip };
            _right = new GUIStyle(_label) { alignment = TextAnchor.MiddleRight };
            _button = new GUIStyle(GUI.skin.button) { richText = true };
            _center = new GUIStyle(_label) { alignment = TextAnchor.MiddleCenter };
        }

        private static Texture2D Solid(Color c)
        {
            var t = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            t.SetPixel(0, 0, c);
            t.Apply();
            return t;
        }
    }
}
