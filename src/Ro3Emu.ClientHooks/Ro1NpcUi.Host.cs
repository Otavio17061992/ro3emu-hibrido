using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Ro3Emu.ClientHooks
{
    /// <summary>
    /// The Unity side of the RO1 windows. IMGUI draws them, but the game reads clicks and keys through UGUI, so:
    /// <list type="bullet">
    /// <item>an invisible raycast Image under each drawn window, on a top overlay canvas, keeps a click on the window
    /// from walking the character or picking a unit behind it (inferred: the world click checks the EventSystem);</item>
    /// <item>number and text input goes into a hidden TMP_InputField (the component of the game's own chat box), focused
    /// while the dialog asks for input, so the game sees a text field in use and leaves its hotkeys alone (inferred);
    /// if it cannot be built, an IMGUI text field takes the input instead.</item>
    /// </list>
    /// </summary>
    internal static partial class Ro1NpcUi
    {
        private const int CanvasOrder = 32500;

        private static GameObject _host;
        private static Ro1NpcUiRunner _runner;
        private static GameObject _canvas;
        private static readonly List<RectTransform> Blockers = new List<RectTransform>();
        private static TMP_InputField _field;
        private static bool _fieldFailed;
        private static byte _fieldMode;

        private static bool FieldReady => _field != null;

        private static void EnsureHost()
        {
            if (_host == null)
            {
                _host = new GameObject("Ro3Emu_Ro1NpcUi");
                UnityEngine.Object.DontDestroyOnLoad(_host);
                _runner = _host.AddComponent<Ro1NpcUiRunner>();
                BuildCanvas();
            }
            if (!_host.activeSelf) _host.SetActive(true);
        }

        private static void HideHost()
        {
            ReleaseField();
            if (_host != null && _host.activeSelf) _host.SetActive(false);
        }

        private static void BuildCanvas()
        {
            _canvas = new GameObject("Ro1NpcUiCanvas", typeof(RectTransform));
            _canvas.transform.SetParent(_host.transform, false);
            var canvas = _canvas.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = CanvasOrder;
            _canvas.AddComponent<GraphicRaycaster>();
        }

        /// <summary>Per frame (Update): keys, the input field, the blockers; the host goes away with the last window.</summary>
        internal static void Tick()
        {
            try
            {
                if (!AnyOpen && _toast == null) { HideHost(); return; }
                UpdateField();
                HandleKeys();
                PlaceBlockers();
            }
            catch (Exception e) { Debug.LogWarning("[Ro3Emu.Ro1Npc] " + e.GetType().Name + ": " + e.Message); }
        }

        private static void HandleKeys()
        {
            if (!AnyOpen) return;
            if (Input.GetKeyDown(KeyCode.Escape)) { Cancel(); return; }
            bool enter = Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter);
            if (enter || (!Typing && Input.GetKeyDown(KeyCode.Space))) Confirm(enter);
        }

        /// <summary>One raycast Image per window drawn by the last OnGUI (screen pixels, top-left origin).</summary>
        private static void PlaceBlockers()
        {
            var rects = DrawnRects;
            while (Blockers.Count < rects.Count) Blockers.Add(NewBlocker());
            for (int i = 0; i < Blockers.Count; i++)
            {
                bool on = i < rects.Count;
                if (Blockers[i].gameObject.activeSelf != on) Blockers[i].gameObject.SetActive(on);
                if (!on) continue;
                Blockers[i].anchoredPosition = new Vector2(rects[i].x, -rects[i].y);
                Blockers[i].sizeDelta = new Vector2(rects[i].width, rects[i].height);
            }
        }

        private static RectTransform NewBlocker()
        {
            var go = new GameObject("Blocker", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(_canvas.transform, false);
            var image = go.GetComponent<Image>();
            image.color = new Color(0, 0, 0, 0);
            image.raycastTarget = true;
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 1);
            return rt;
        }

        // ---- Input field ----

        private static void UpdateField()
        {
            if (!Typing || Busy) { ReleaseField(); return; }
            if (!EnsureField()) return;
            byte mode = _dialog.DialogMode;
            if (_fieldMode != mode)
            {
                _fieldMode = mode;
                _field.contentType = mode == HybridNpcProtocol.DialogModeInputInt ? TMP_InputField.ContentType.IntegerNumber : TMP_InputField.ContentType.Standard;
                _field.characterLimit = mode == HybridNpcProtocol.DialogModeInputInt ? 11 : HybridNpcProtocol.MaxInputStringBytes;
                _field.text = _input ?? "";
            }
            if (!_field.isFocused) _field.ActivateInputField();
            _input = _field.text;
        }

        private static void ReleaseField()
        {
            _fieldMode = 0;
            if (_field == null) return;
            if (_field.isFocused) _field.DeactivateInputField();
            var events = EventSystem.current;
            if (events != null && events.currentSelectedGameObject == _field.gameObject) events.SetSelectedGameObject(null);
        }

        private static bool EnsureField()
        {
            if (_field != null) return true;
            if (_fieldFailed || _canvas == null) return false;
            try
            {
                var go = new GameObject("Ro1NpcInput", typeof(RectTransform));
                go.transform.SetParent(_canvas.transform, false);
                var rt = (RectTransform)go.transform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 1);
                rt.anchoredPosition = new Vector2(-4000, 4000); // off screen: IMGUI draws the text
                rt.sizeDelta = new Vector2(200, 30);
                var area = new GameObject("TextArea", typeof(RectTransform));
                area.transform.SetParent(go.transform, false);
                var text = new GameObject("Text", typeof(RectTransform));
                text.transform.SetParent(area.transform, false);
                var label = text.AddComponent<TextMeshProUGUI>();
                label.color = new Color(0, 0, 0, 0);
                _field = go.AddComponent<TMP_InputField>();
                _field.textViewport = (RectTransform)area.transform;
                _field.textComponent = label;
                _field.lineType = TMP_InputField.LineType.SingleLine;
                _field.customCaretColor = true;
                _field.caretColor = new Color(0, 0, 0, 0);
                _field.selectionColor = new Color(0, 0, 0, 0);
                return true;
            }
            catch (Exception e)
            {
                _fieldFailed = true;
                _field = null;
                Debug.LogWarning("[Ro3Emu.Ro1Npc] hidden input field unavailable, IMGUI input instead: " + e.Message);
                return false;
            }
        }
    }

    internal sealed class Ro1NpcUiRunner : MonoBehaviour
    {
        private void Update() => Ro1NpcUi.Tick();

        private void OnGUI()
        {
            try { Ro1NpcUi.DrawGui(); }
            catch (Exception e) { Debug.LogWarning("[Ro3Emu.Ro1Npc] GUI: " + e.Message); }
        }
    }
}
