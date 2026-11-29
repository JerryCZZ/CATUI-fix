using System;
using System.IO;
using System.Reflection;
using UnityEngine;

public static class CatuiQuantityDialog
{
    private static XUiC_ItemStack selected;
    private static string origin;
    private static int openSlot;
    private static string amountText;
    private static bool visible;
    private static string feedbackText;
    private static int closedFrame = -10000;
    private static int lastShortcutFrame = -1;
    private static bool enterHeld;
    private static bool escapeHeld;
    private static bool newEscapeHeld;
    private static bool inputSystemResolved;
    private static PropertyInfo keyboardCurrentProperty;
    private static PropertyInfo escapeKeyProperty;
    private static PropertyInfo keyIsPressedProperty;
    private static PropertyInfo keyWasPressedProperty;


    public static bool BlocksPointerAtCurrentPosition()
    {
        if (!visible && Time.frameCount != closedFrame) return false;
        var mouse = Input.mousePosition;
        var guiPoint = new Vector2(mouse.x, Screen.height - mouse.y);
        return rect.Contains(guiPoint);
    }
    private static bool clearInitialFocus;
    private const float DialogWidth = 304f;
    private const float BaseHeight = 110f;
    private const float FeedbackHeight = 134f;
    private const float HeaderHeight = 30f;
    private static Rect rect = new Rect(0, 0, DialogWidth, BaseHeight);

    private static GUIStyle transparentStyle, titleStyle, counterStyle, hintStyle, fieldStyle, feedbackStyle;
    private static GUIStyle minusStyle, plusStyle, confirmStyle, cancelStyle;
    private static Texture2D bodyTex, headerTex, borderTex, accentTex, separatorTex;
    private static Font gameFont;
    private static Texture2D plusIcon, minusIcon, confirmIcon, cancelIcon;
    private static readonly Color32 PlusTint = new Color32(255, 255, 255, 255);
    private static readonly Color32 ConfirmTint = new Color32(67, 207, 124, 255);
    private static readonly Color32 CancelTint = new Color32(255, 96, 96, 255);
    private static bool stylesReady;

    public static bool Visible { get { return visible; } }

    public static bool SuppressesEscape
    {
        get { return visible || Time.frameCount - closedFrame <= 1; }
    }

    public static void Open(XUiC_ItemStack slot, string source)
    {
        if (slot == null || slot.itemStack == null || slot.itemStack.IsEmpty()) return;
        if (source != "Backpack" && source != "Loot") return;
        try
        {
            XUiC_LootWindow loot = slot.xui.GetChildByType<XUiC_LootWindow>();
            if (loot == null || !loot.IsOpen) return;

            selected = slot;
            origin = source;
            openSlot = slot.SlotNumber;
            amountText = slot.itemStack.count.ToString();
            feedbackText = null;
            rect.width = DialogWidth;
            rect.height = BaseHeight;
            float guiY = Screen.height - Input.mousePosition.y;
            rect.x = Mathf.Clamp(Input.mousePosition.x - rect.width * .5f, 8f,
                                 Mathf.Max(8f, Screen.width - rect.width - 8f));
            rect.y = Mathf.Clamp(guiY - rect.height - 12f, 8f,
                                 Mathf.Max(8f, Screen.height - rect.height - 8f));
            visible = true;
            clearInitialFocus = true;
            enterHeld = Input.GetKey(KeyCode.Return) || Input.GetKey(KeyCode.KeypadEnter);
            escapeHeld = Input.GetKey(KeyCode.Escape);
            newEscapeHeld = IsInputSystemEscapePressed();
        }
        catch (Exception ex)
        {
            Log.Warning("[CATUI][QuantityDialog] OPEN failed: " + ex);
            Close();
        }
    }

    private static void Close()
    {
        if (visible) closedFrame = Time.frameCount;
        visible = false;
        feedbackText = null;
        selected = null;
        clearInitialFocus = false;
    }

    private static bool StillValid()
    {
        try
        {
            if (selected == null || selected.xui == null ||
                selected.itemStack == null || selected.itemStack.IsEmpty())
                return false;
            var loot = selected.xui.GetChildByType<XUiC_LootWindow>();
            return loot != null && loot.IsOpen &&
                   selected.SlotNumber == openSlot && selected.itemStack.count > 0;
        }
        catch { return false; }
    }

    public static void Render()
    {
        if (!visible) return;
        if (!StillValid()) { Close(); return; }
        try
        {
            EnsureStyles();
            Event e = Event.current;
            if (e != null && (e.type == EventType.KeyDown || e.rawType == EventType.KeyDown))
            {
                if (e.keyCode == KeyCode.Escape)
                {
                    TryShortcut(false, "IMGUI");
                    if (e.type != EventType.Used) e.Use();
                    return;
                }
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter ||
                    e.character == '\n' || e.character == '\r')
                {
                    TryShortcut(true, "IMGUI");
                    if (e.type != EventType.Used) e.Use();
                    return;
                }
            }
            rect = GUI.Window(82416, rect, DrawWindow, GUIContent.none, transparentStyle);
        }
        catch (Exception ex)
        {
            Log.Warning("[CATUI][QuantityDialog] Render failed: " + ex.Message);
            Close();
        }
    }

    public static void PollShortcuts()
    {
        if (!visible) return;
        try
        {
            bool escape = Input.GetKey(KeyCode.Escape);
            bool enter = Input.GetKey(KeyCode.Return) || Input.GetKey(KeyCode.KeypadEnter);
            bool newEscape = IsInputSystemEscapePressed();
            bool escapePressed = Input.GetKeyDown(KeyCode.Escape) ||
                                 (escape && !escapeHeld) ||
                                 (newEscape && !newEscapeHeld) ||
                                 WasInputSystemEscapePressedThisFrame();
            bool enterPressed = Input.GetKeyDown(KeyCode.Return) ||
                                Input.GetKeyDown(KeyCode.KeypadEnter) ||
                                (enter && !enterHeld);
            escapeHeld = escape;
            newEscapeHeld = newEscape;
            enterHeld = enter;
            if (escapePressed) TryShortcut(false, "Update");
            else if (enterPressed) TryShortcut(true, "Update");
        }
        catch (Exception ex)
        {
            Log.Warning("[CATUI][QuantityDialog] Keyboard polling failed: " + ex.Message);
        }
    }

    private static object InputSystemEscapeKey()
    {
        if (!inputSystemResolved)
        {
            inputSystemResolved = true;
            try
            {
                Type keyboardType = Type.GetType("UnityEngine.InputSystem.Keyboard, Unity.InputSystem", false);
                if (keyboardType == null) return null;
                const BindingFlags f = BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance;
                keyboardCurrentProperty = keyboardType.GetProperty("current", f);
                escapeKeyProperty = keyboardType.GetProperty("escapeKey", f);
                if (escapeKeyProperty != null)
                {
                    Type keyType = escapeKeyProperty.PropertyType;
                    keyIsPressedProperty = keyType.GetProperty("isPressed", f);
                    keyWasPressedProperty = keyType.GetProperty("wasPressedThisFrame", f);
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[CATUI][QuantityDialog] InputSystem Escape discovery: " + ex.Message);
            }
        }
        try
        {
            object keyboard = keyboardCurrentProperty == null ? null : keyboardCurrentProperty.GetValue(null, null);
            return keyboard == null || escapeKeyProperty == null ? null : escapeKeyProperty.GetValue(keyboard, null);
        }
        catch { return null; }
    }

    private static bool IsInputSystemEscapePressed()
    {
        try
        {
            object key = InputSystemEscapeKey();
            return key != null && keyIsPressedProperty != null &&
                   (bool)keyIsPressedProperty.GetValue(key, null);
        }
        catch { return false; }
    }

    private static bool WasInputSystemEscapePressedThisFrame()
    {
        try
        {
            object key = InputSystemEscapeKey();
            return key != null && keyWasPressedProperty != null &&
                   (bool)keyWasPressedProperty.GetValue(key, null);
        }
        catch { return false; }
    }

    private static void TryShortcut(bool confirm, string source)
    {
        if (!visible || lastShortcutFrame == Time.frameCount) return;
        lastShortcutFrame = Time.frameCount;
        if (confirm) ConfirmPreview();
        else Close();
    }

    private static void DrawWindow(int id)
    {
        Event keyEvent = Event.current;
        if (keyEvent != null && keyEvent.type == EventType.KeyDown &&
            keyEvent.keyCode == KeyCode.Escape)
        {
            TryShortcut(false, "Field");
            keyEvent.Use();
            return;
        }
        int available = selected.itemStack.count;
        float w = rect.width;
        float h = rect.height;

        GUI.DrawTexture(new Rect(0, 0, w, h), bodyTex, ScaleMode.StretchToFill);
        GUI.DrawTexture(new Rect(0, 0, w, HeaderHeight), headerTex, ScaleMode.StretchToFill);
        DrawFrame(new Rect(0, 0, w, h), borderTex);
        GUI.DrawTexture(new Rect(0, HeaderHeight, w, 1), borderTex, ScaleMode.StretchToFill);
        GUI.Label(new Rect(10, 0, w - 90, HeaderHeight), "QUANTITY TRANSFER", titleStyle);
        GUI.Label(new Rect(w - 90, 0, 80, HeaderHeight), "/ " + available, counterStyle);

        float top = HeaderHeight + 9f;
        if (IconButton(new Rect(10, top, 40, 40), minusIcon, "\u2212", minusStyle, PlusTint)) Change(-1);
        GUI.SetNextControlName("CATUI_QTY_AMOUNT");
        string edited = GUI.TextField(new Rect(54, top, 96, 40), amountText ?? "1", 12, fieldStyle);
        if (edited != amountText)
        {
            amountText = DigitsOnly(edited);
            feedbackText = null;
            rect.height = BaseHeight;
        }
        if (IconButton(new Rect(154, top, 40, 40), plusIcon, "+", plusStyle, PlusTint)) Change(+1);

        GUI.DrawTexture(new Rect(202, top + 4, 1, 32), separatorTex, ScaleMode.StretchToFill);
        if (IconButton(new Rect(210, top, 40, 40), confirmIcon, "\u2713", confirmStyle, ConfirmTint)) ConfirmPreview();
        if (IconButton(new Rect(254, top, 40, 40), cancelIcon, "\u00D7", cancelStyle, CancelTint)) Close();

        GUI.Label(new Rect(10, top + 44, w - 20, 18), "ENTER  confirm      ESC  cancel", hintStyle);
        if (!string.IsNullOrEmpty(feedbackText))
        {
            GUI.DrawTexture(new Rect(10, top + 66, 3, 18), accentTex, ScaleMode.StretchToFill);
            GUI.Label(new Rect(18, top + 66, w - 28, 18), feedbackText, feedbackStyle);
        }

        if (clearInitialFocus && Event.current.type == EventType.Layout)
        {
            GUI.FocusControl(null);
            clearInitialFocus = false;
        }
        GUI.DragWindow(new Rect(0, 0, w, HeaderHeight));
    }

    private static bool IconButton(Rect r, Texture2D icon, string fallback, GUIStyle style, Color tint)
    {
        if (icon == null)
            return GUI.Button(r, fallback, style);
        bool pressed = GUI.Button(r, GUIContent.none, style);
        if (Event.current.type == EventType.Repaint)
        {
            float max = Mathf.Min(r.width, r.height) - 18f;
            float scale = Mathf.Min(max / icon.width, max / icon.height);
            float iw = Mathf.Round(icon.width * scale);
            float ih = Mathf.Round(icon.height * scale);
            Rect target = new Rect(Mathf.Round(r.x + (r.width - iw) * .5f), Mathf.Round(r.y + (r.height - ih) * .5f), iw, ih);
            Color previous = GUI.color;
            GUI.color = tint;
            GUI.DrawTexture(target, icon, ScaleMode.ScaleToFit, true);
            GUI.color = previous;
        }
        return pressed;
    }

    private static Texture2D LoadIcon(string name)
    {
        try
        {
            string folder = Path.GetDirectoryName(typeof(CatuiQuantityDialog).Assembly.Location);
            string path = Path.Combine(Path.Combine(Path.Combine(folder, "UIAtlases"), "UIAtlas"), name + ".png");
            if (!File.Exists(path))
            {
                Log.Warning("[CATUI][QuantityDialog] Icon missing: " + path);
                return null;
            }
            var tex = new Texture2D(2, 2, TextureFormat.ARGB32, false);
            if (!ImageConversion.LoadImage(tex, File.ReadAllBytes(path)))
                return null;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            return tex;
        }
        catch (Exception ex)
        {
            Log.Warning("[CATUI][QuantityDialog] Icon load failed: " + name + " " + ex.Message);
            return null;
        }
    }

    private static void DrawFrame(Rect r, Texture2D tex)
    {
        GUI.DrawTexture(new Rect(r.x, r.y, r.width, 1), tex, ScaleMode.StretchToFill);
        GUI.DrawTexture(new Rect(r.x, r.yMax - 1, r.width, 1), tex, ScaleMode.StretchToFill);
        GUI.DrawTexture(new Rect(r.x, r.y, 1, r.height), tex, ScaleMode.StretchToFill);
        GUI.DrawTexture(new Rect(r.xMax - 1, r.y, 1, r.height), tex, ScaleMode.StretchToFill);
    }

    private static string DigitsOnly(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";
        char[] result = new char[raw.Length];
        int n = 0;
        for (int i = 0; i < raw.Length; i++)
        {
            if (raw[i] >= '0' && raw[i] <= '9')
                result[n++] = raw[i];
        }
        return new string(result, 0, n);
    }

    private static void Change(int delta)
    {
        if (!StillValid()) { Close(); return; }
        int available = selected.itemStack.count;
        int current = CatuiQuantityTransferRules.NormalizeAmount(amountText, available);
        long next = (long)current + delta;
        feedbackText = null;
        rect.height = BaseHeight;
        amountText = Math.Max(1L, Math.Min((long)available, next)).ToString();
    }

    private static void ConfirmPreview()
    {
        if (!StillValid()) { Close(); return; }
        int available = selected.itemStack.count;
        int requested = CatuiQuantityTransferRules.NormalizeAmount(amountText, available);
        amountText = requested.ToString();

        CatuiQuantityBackendResult result = CatuiQuantityBackend.TryTransfer(selected, origin, requested);
        if (result.Status == CatuiQuantityBackendStatus.Completed ||
            result.Status == CatuiQuantityBackendStatus.Partial)
        {
            Close();
        }
        else
        {
            if (result.Status == CatuiQuantityBackendStatus.NotEnoughSpace)
                PlayNotEnoughSpaceSound();
            feedbackText = result.Status == CatuiQuantityBackendStatus.NotEnoughSpace ?
                "Not enough space" : "Transfer unavailable";
            rect.height = FeedbackHeight;
            rect.y = Mathf.Clamp(rect.y, 8f, Mathf.Max(8f, Screen.height - rect.height - 8f));
            Log.Warning("[CATUI][QuantityDialog] Transfer not performed: " + result.Message);
        }
    }

    private static void PlayNotEnoughSpaceSound()
    {
        try
        {
            if (selected == null || selected.xui == null) return;
            MethodInfo playBack = selected.xui.GetType().GetMethod(
                "PlayMenuBackSound", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                null, Type.EmptyTypes, null);
            if (playBack != null)
                playBack.Invoke(selected.xui, null);
        }
        catch (Exception ex)
        {
            Log.Warning("[CATUI][QuantitySound] Not enough space sound failed: " + ex.GetBaseException().Message);
        }
    }

    private static void EnsureStyles()
    {
        if (stylesReady) return;
        stylesReady = true;
        gameFont = FindGameFont();
        plusIcon = LoadIcon("catui_qt_PlusMark");
        minusIcon = LoadIcon("catui_qt_MinusMark");
        confirmIcon = LoadIcon("catui_qt_ConfirmMark");
        cancelIcon = LoadIcon("catui_qt_CancelMark");

        Color32 slotFill = new Color32(18, 18, 18, 235);
        Color32 slotHoverFill = new Color32(45, 45, 45, 245);
        Color32 slotBorder = new Color32(96, 96, 96, 255);
        Color32 highlight = new Color32(250, 255, 163, 255);

        bodyTex = Solid(new Color32(28, 28, 28, 238));
        headerTex = Solid(new Color32(0, 0, 0, 245));
        borderTex = Solid(new Color32(70, 70, 70, 255));
        accentTex = Solid(new Color32(255, 96, 96, 255));
        separatorTex = Solid(new Color32(96, 96, 96, 200));

        transparentStyle = new GUIStyle(GUI.skin.window);
        transparentStyle.normal.background = null;
        transparentStyle.onNormal.background = null;
        transparentStyle.border = new RectOffset(0,0,0,0);
        transparentStyle.padding = new RectOffset(0,0,0,0);
        transparentStyle.margin = new RectOffset(0,0,0,0);

        titleStyle = TextStyle(16, FontStyle.Bold, Color.white, TextAnchor.MiddleLeft);
        counterStyle = TextStyle(13, FontStyle.Bold, new Color32(170, 170, 170, 255), TextAnchor.MiddleRight);
        hintStyle = TextStyle(11, FontStyle.Normal, new Color32(150, 150, 150, 255), TextAnchor.MiddleCenter);
        feedbackStyle = TextStyle(12, FontStyle.Bold, new Color32(235, 110, 100, 255), TextAnchor.MiddleLeft);

        fieldStyle = new GUIStyle(GUI.skin.textField);
        if (gameFont != null) fieldStyle.font = gameFont;
        fieldStyle.alignment = TextAnchor.MiddleCenter;
        fieldStyle.fontSize = 20;
        fieldStyle.fontStyle = FontStyle.Bold;
        fieldStyle.normal.background = Framed(96, 40, slotFill, slotBorder);
        fieldStyle.hover.background = Framed(96, 40, slotHoverFill, slotBorder);
        fieldStyle.focused.background = Framed(96, 40, slotHoverFill, highlight);
        fieldStyle.normal.textColor = Color.white;
        fieldStyle.hover.textColor = Color.white;
        fieldStyle.focused.textColor = Color.white;
        fieldStyle.border = new RectOffset(0,0,0,0);
        fieldStyle.padding = new RectOffset(5,5,3,3);

        Texture2D slot = Framed(40, 40, slotFill, slotBorder);
        Texture2D slotHover = Framed(40, 40, slotHoverFill, highlight);
        minusStyle = SlotStyle(slot, slotHover, Color.white, 24);
        plusStyle = SlotStyle(slot, slotHover, Color.white, 24);
        confirmStyle = SlotStyle(slot, slotHover, new Color32(120, 205, 95, 255), 24);
        cancelStyle = SlotStyle(slot, slotHover, new Color32(225, 85, 75, 255), 26);
    }

    private static GUIStyle TextStyle(int size, FontStyle fontStyle, Color color, TextAnchor anchor)
    {
        var style = new GUIStyle(GUI.skin.label);
        if (gameFont != null) style.font = gameFont;
        style.alignment = anchor;
        style.fontSize = size;
        style.fontStyle = fontStyle;
        style.normal.textColor = color;
        style.padding = new RectOffset(0,0,0,0);
        return style;
    }

    private static GUIStyle SlotStyle(Texture2D normal, Texture2D hover, Color textColor, int fontSize)
    {
        var style = new GUIStyle(GUI.skin.button);
        style.normal.background = normal;
        style.hover.background = hover;
        style.active.background = hover;
        style.focused.background = normal;
        style.normal.textColor = textColor;
        style.hover.textColor = textColor;
        style.active.textColor = textColor;
        style.focused.textColor = textColor;
        style.alignment = TextAnchor.MiddleCenter;
        style.fontSize = fontSize;
        style.fontStyle = FontStyle.Bold;
        style.border = new RectOffset(0,0,0,0);
        style.padding = new RectOffset(0,0,0,0);
        style.contentOffset = Vector2.zero;
        return style;
    }

    private static Font FindGameFont()
    {
        try
        {
            Font[] fonts = Resources.FindObjectsOfTypeAll<Font>();
            string[] preferred = { "bebas", "oswald", "teko", "bigjohn", "industry", "referencefont" };
            foreach (string key in preferred)
                foreach (Font font in fonts)
                    if (font != null && font.name.ToLowerInvariant().Contains(key))
                    {
                        return font;
                    }
        }
        catch (Exception ex)
        {
            Log.Warning("[CATUI][QuantityDialog] Font lookup failed: " + ex.Message);
        }
        return null;
    }

    private static Texture2D Solid(Color32 color)
    {
        var tex = new Texture2D(1,1,TextureFormat.ARGB32,false);
        tex.SetPixel(0,0,color);
        tex.Apply();
        return tex;
    }

    private static Texture2D Framed(int width, int height, Color32 fill, Color32 border)
    {
        var tex = new Texture2D(width,height,TextureFormat.ARGB32,false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Point;
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                tex.SetPixel(x, y, x == 0 || y == 0 || x == width - 1 || y == height - 1 ? border : fill);
        tex.Apply();
        return tex;
    }
}
