using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Ro3Emu.ClientHooks
{
    /// <summary>
    /// Hybrid (RO1 gameplay, RO3 look): the PC HUD's 12 shortcut slots (two rows, keys 1-4 Q E and 5-0) become one RO1
    /// style row at the top of the screen, labelled F1..F12, in a light RO1 window. F1..F12 press the slot's own key, so
    /// the game's skill and item logic is unchanged. Slots are found by their key label (a TMP text named *Key*), so the
    /// layout does not depend on the containers' names. Off when &lt;client&gt;/ro3emu/ro1layout.off exists.
    /// </summary>
    public static class Ro1Layout
    {
        private const string Widget = "UI_Sys_MainWidget_PC(Clone)";
        private const string SafeScreen = "Root/Group_SafeScreen";
        private const string BottomMid = "Root/Group_SafeScreen/Transf_Mid/Pan_BottomMid";
        private const string BarName = "Ro3Emu_Ro1Bar";

        /// <summary>RO3's key labels in RO1 order: they become F1..F12.</summary>
        private static readonly string[] Order = { "1", "2", "3", "4", "Q", "E", "5", "6", "7", "8", "9", "0" };

        private static readonly bool Disabled = File.Exists(Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "ro3emu", "ro1layout.off"));

        private sealed class Slot
        {
            public RectTransform Root;
            public TMP_Text Label;
            public Key Key;
            public int Index;
            public Vector3 BaseScale;
            public float NaturalSize;
        }

        private static readonly List<Slot> Slots = new List<Slot>();
        private static int _widgetId;
        private static RectTransform _bar;
        private static Key? _pressed;
        private static int _releaseFrame;

        /// <summary>Every frame: F1..F12 press the slot keys.</summary>
        public static void Keys()
        {
            if (Disabled || Slots.Count == 0) return;
            try
            {
                var kb = Keyboard.current;
                if (kb == null) return;
                if (_pressed is Key held && Time.frameCount >= _releaseFrame)
                {
                    Queue(kb, null, held);
                    _pressed = null;
                }
                if (_pressed != null) return;
                foreach (var s in Slots)
                {
                    if (!kb[Key.F1 + s.Index].wasPressedThisFrame) continue;
                    Queue(kb, s.Key, null);
                    _pressed = s.Key;
                    _releaseFrame = Time.frameCount + 2;
                    break;
                }
            }
            catch (Exception e)
            {
                Debug.LogError("[Ro3Emu.Ro1Layout] keys: " + e);
                Slots.Clear();
            }
        }

        /// <summary>The keyboard as it is, plus <paramref name="add"/>, minus <paramref name="remove"/>.</summary>
        private static void Queue(Keyboard kb, Key? add, Key? remove)
        {
            var keys = new List<Key>();
            foreach (var k in kb.allKeys)
                if (k != null && k.isPressed && k.keyCode != remove) keys.Add(k.keyCode);
            if (add is Key a && !keys.Contains(a)) keys.Add(a);
            InputSystem.QueueStateEvent(kb, new KeyboardState(keys.ToArray()));
        }

        /// <summary>Every 10th frame: find the slots once per HUD, then keep them in the RO1 row.</summary>
        public static void Tick()
        {
            if (Disabled) return;
            var widget = GameObject.Find(Widget);
            if (widget == null) { Slots.Clear(); return; }
            var safe = widget.transform.Find(SafeScreen) as RectTransform;
            var bottom = widget.transform.Find(BottomMid);
            if (safe == null || bottom == null) return;
            if (_widgetId != widget.GetInstanceID() || _bar == null || Slots.Any(s => s.Root == null))
            {
                _widgetId = widget.GetInstanceID();
                Slots.Clear();
                _bar = CreateBar(safe);
                _search = 0;
            }
            // The HUD builds its rows at different moments: keep looking until all 12 slots are in the bar.
            if (Slots.Count < Order.Length && _search-- <= 0)
            {
                _search = 30;
                int before = Slots.Count;
                Discover(bottom);
                for (int i = before; i < Slots.Count; i++) Attach(Slots[i]);
                Slots.Sort((a, b) => a.Index.CompareTo(b.Index));
            }
            Layout(safe);
        }

        private static int _search;

        /// <summary>The slots at this share of RO3's size: RO3 draws them for a bottom bar, large for RO1's top row.</summary>
        private const float SlotScale = 0.72f;
        private static RectTransform _safe;

        /// <summary>Where the player dragged the bar, as a share of the safe screen (0,0 = top centre); kept between runs.</summary>
        private static float OffsetX = PlayerPrefs.GetFloat("Ro3Emu.Ro1Bar.X", 0f), OffsetY = PlayerPrefs.GetFloat("Ro3Emu.Ro1Bar.Y", 0f);

        /// <summary>Dragging the bar's frame moves it, like an RO1 window.</summary>
        private sealed class BarDrag : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
        {
            private Vector2 _last;

            public void OnBeginDrag(PointerEventData e) => _last = e.position;

            public void OnDrag(PointerEventData e)
            {
                if (_safe == null) return;
                // Screen pixels to shares of the screen.
                Vector2 d = e.position - _last;
                _last = e.position;
                OffsetX = Mathf.Clamp(OffsetX + d.x / Mathf.Max(Screen.width, 1), -0.45f, 0.45f);
                OffsetY = Mathf.Clamp(OffsetY + d.y / Mathf.Max(Screen.height, 1), -0.9f, 0f);
                Layout(_safe);
            }

            public void OnEndDrag(PointerEventData e)
            {
                PlayerPrefs.SetFloat("Ro3Emu.Ro1Bar.X", OffsetX);
                PlayerPrefs.SetFloat("Ro3Emu.Ro1Bar.Y", OffsetY);
                PlayerPrefs.Save();
            }
        }

        /// <summary>Adds the slots not found yet (appended; the caller attaches and sorts them).</summary>
        private static void Discover(Transform root)
        {
            int known = Slots.Count;
            var labels = new List<(TMP_Text Text, string Key)>();
            foreach (var t in root.GetComponentsInChildren<TMP_Text>(true))
            {
                if (t.name.IndexOf("Key", StringComparison.OrdinalIgnoreCase) < 0) continue;
                string k = (t.text ?? "").Trim().ToUpperInvariant();
                if (Array.IndexOf(Order, k) >= 0 && labels.All(l => l.Key != k)) labels.Add((t, k));
            }
            var log = new System.Text.StringBuilder("[Ro3Emu.Ro1Layout] slots:");
            foreach (var (text, key) in labels)
            {
                if (Slots.Any(sl => Order[sl.Index] == key)) continue;
                // The slot is the highest ancestor holding no other key label.
                Transform slot = text.transform;
                for (var p = slot.parent; p != null && p != root; p = p.parent)
                {
                    if (labels.Count(l => l.Text.transform.IsChildOf(p)) > 1) break;
                    slot = p;
                }
                // Only an item slot (PropsItemNN): after F1 (the game's hide-HUD key) the moved slots are gone from here and
                // the climb would stop at a whole container.
                if (!(slot is RectTransform rt) || !rt.name.Contains("Item", StringComparison.Ordinal)) continue;
                int index = Array.IndexOf(Order, key);
                Slots.Add(new Slot { Root = rt, Label = text, Key = KeyOf(key), Index = index });
                log.Append(' ').Append(key).Append(':').Append(rt.name);
            }
            // The skill row (1-4 Q E) draws its key differently: take its slots by name (Cell_RTransform/
            // UI_Com_JoyStickSkillItemWidget0..5_RTransform) and give them a copy of an item slot's label.
            string[] skillKeys = { "1", "2", "3", "4", "Q", "E" };
            var template = Slots.Select(sl => sl.Label).FirstOrDefault(l => l != null);
            foreach (var t in root.GetComponentsInChildren<RectTransform>(true))
            {
                if (t.parent == null || t.parent.name != "Cell_RTransform") continue;
                const string prefix = "UI_Com_JoyStickSkillItemWidget";
                if (!t.name.StartsWith(prefix, StringComparison.Ordinal)) continue;
                if (!int.TryParse(t.name.Substring(prefix.Length).Replace("_RTransform", ""), out int n) || n < 0 || n >= skillKeys.Length) continue;
                string key = skillKeys[n];
                if (Slots.Any(sl => Order[sl.Index] == key)) continue;
                foreach (var g in t.GetComponentsInChildren<Graphic>(true))
                    if (g.name.Contains("Key", StringComparison.OrdinalIgnoreCase))
                        log.Append(" [").Append(key).Append(" key graphic ").Append(g.GetType().Name).Append(' ').Append(g.name)
                           .Append(g is Text ut ? " '" + ut.text + "'" : "").Append(']');
                TMP_Text label = null;
                if (template != null)
                {
                    label = UnityEngine.Object.Instantiate(template, t, false);
                    label.name = "Ro3Emu_Ro1Key";
                    label.gameObject.SetActive(true);
                    var lr = label.rectTransform;
                    lr.anchorMin = lr.anchorMax = lr.pivot = new Vector2(0f, 1f);
                    lr.anchoredPosition = new Vector2(4f, -2f);
                }
                int index = Array.IndexOf(Order, key);
                Slots.Add(new Slot { Root = t, Label = label, Key = KeyOf(key), Index = index });
                log.Append(' ').Append(key).Append(':').Append(t.name);
            }
            if (Slots.Count > known) Debug.Log(log.ToString());
        }

        private static Key KeyOf(string label) => label switch
        {
            "Q" => Key.Q,
            "E" => Key.E,
            "0" => Key.Digit0,
            _ => Key.Digit1 + (label[0] - '1'),
        };

        private static RectTransform CreateBar(RectTransform safe)
        {
            var old = safe.Find(BarName);
            if (old != null) UnityEngine.Object.Destroy(old.gameObject);
            var go = new GameObject(BarName, typeof(RectTransform));
            go.layer = safe.gameObject.layer;
            var bar = (RectTransform)go.transform;
            bar.SetParent(safe, false);
            bar.SetAsLastSibling();
            go.SetActive(false); // shown by Layout once slots are in
            var border = Panel(bar, "Border", new Color32(0x5F, 0x72, 0x9A, 0xF2), 0f);
            border.GetComponent<Image>().raycastTarget = true; // the frame is the handle that moves the bar
            border.gameObject.AddComponent<BarDrag>();
            Panel(bar, "Body", new Color32(0xE6, 0xEC, 0xF6, 0xE0), 2f);
            for (int i = 0; i < Order.Length; i++)
            {
                // Holes the slots sit in, like RO1's grey squares.
                var hole = Panel(bar, "Hole" + (i + 1), new Color32(0xB9, 0xC4, 0xD8, 0xFF), 0f);
                hole.anchorMin = hole.anchorMax = new Vector2(0.5f, 0.5f);
            }
            return bar;
        }

        private static void Attach(Slot s)
        {
            if (_bar == null || s.Root == null) return;
            foreach (var group in s.Root.parent.GetComponents<LayoutGroup>()) group.enabled = false;
            s.Root.SetParent(_bar, true);
            s.Root.gameObject.SetActive(true); // RO1 shows all slots, empty ones too
            s.BaseScale = s.Root.localScale;
            s.NaturalSize = SlotSize(s.Root);
            s.Root.localScale = s.BaseScale * SlotScale;
        }

        private static void Layout(RectTransform safe)
        {
            if (_bar == null) return;
            // Hidden until it has slots: an empty bar is a default-size box in the middle of the screen.
            bool ready = Slots.Count > 0;
            if (_bar.gameObject.activeSelf != ready) _bar.gameObject.SetActive(ready);
            if (!ready) return;
            var corners = new Vector3[4];
            safe.GetWorldCorners(corners); // 0 bottom-left, 1 top-left, 2 top-right
            float safeHeight = corners[1].y - corners[0].y;
            float size = Slots[0].NaturalSize * SlotScale;
            if (size <= 0f) size = safeHeight * 0.06f;
            float gap = size * 0.12f, pad = size * 0.16f;
            int n = Order.Length;
            float width = n * size + (n - 1) * gap;
            float safeWidth = corners[2].x - corners[1].x;
            float centreX = (corners[1].x + corners[2].x) / 2f + OffsetX * safeWidth;
            float topY = corners[1].y - safeHeight * 0.01f + OffsetY * safeHeight;
            _safe = safe;
            float rowY = topY - pad - size / 2f;
            float z = Slots[0].Root.position.z;

            var scale = _bar.lossyScale;
            float sx = Mathf.Max(scale.x, 1e-6f), sy = Mathf.Max(scale.y, 1e-6f);
            _bar.position = new Vector3(centreX, rowY, z);
            _bar.sizeDelta = new Vector2((width + pad * 2f) / sx, (size + pad * 2f) / sy);

            for (int i = 0; i < n; i++)
            {
                var hole = _bar.Find("Hole" + (i + 1)) as RectTransform;
                if (hole == null) continue;
                hole.position = new Vector3(centreX - width / 2f + size / 2f + i * (size + gap), rowY, z);
                hole.sizeDelta = new Vector2(size * 1.04f / sx, size * 1.04f / sy);
            }
            foreach (var s in Slots)
            {
                if (s.Root == null) continue;
                var target = new Vector3(centreX - width / 2f + size / 2f + s.Index * (size + gap), rowY, z);
                if ((s.Root.position - target).sqrMagnitude > 1e-8f) s.Root.position = target;
                string want = Order[s.Index]; // the game's own keys (F-keys clashed with shops and panels)
                if (s.Label != null && s.Label.text != want) s.Label.text = want;
            }
        }

        /// <summary>World size of a slot: its own rect, else the box of what it draws.</summary>
        private static float SlotSize(RectTransform slot)
        {
            var c = new Vector3[4];
            slot.GetWorldCorners(c);
            float w = c[2].x - c[0].x, h = c[1].y - c[0].y;
            if (w > 1e-4f && h > 1e-4f) return Mathf.Max(w, h);
            float minX = float.MaxValue, maxX = float.MinValue;
            foreach (var g in slot.GetComponentsInChildren<Graphic>(false))
            {
                g.rectTransform.GetWorldCorners(c);
                minX = Mathf.Min(minX, c[0].x);
                maxX = Mathf.Max(maxX, c[2].x);
            }
            return maxX > minX ? maxX - minX : 0f;
        }

        private static RectTransform Panel(RectTransform parent, string name, Color color, float inset)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.layer = parent.gameObject.layer;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(inset, inset);
            rt.offsetMax = new Vector2(-inset, -inset);
            var image = go.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false; // clicks go through to the slots
            return rt;
        }
    }
}
