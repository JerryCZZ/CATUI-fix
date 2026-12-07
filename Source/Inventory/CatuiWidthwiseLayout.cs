using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml.Linq;

public static class CatuiWidthwiseLayout
{
    public const int WindowWidth = 1030;
    public const int Columns = 16;
    public const int VisibleRows = 6;
    public const int HeaderHeight = 43;
    private const int Tolerance = 20;
    private const int MinStretchWidth = 100;
    private const string DoneAttribute = "catui_widthwise_done";

    private static readonly HashSet<string> StretchedWindows = new HashSet<string>
    {
        "windowBackpack", "itemInfoPanel", "emptyInfoPanel", "craftingInfoPanel", "buffInfoPanel", "serviceInfoPanel"
    };

    public static int CellSize
    {
        get { return (WindowWidth - 16) / Columns; }
    }

    public static int ContentHeight
    {
        get { return CellSize * VisibleRows; }
    }

    public static void Apply(XElement window)
    {
        if (window == null || window.Name.LocalName != "window" || !CatuiInventoryCellSizePatch.WidthwiseLayoutActive)
            return;
        string name = (string)window.Attribute("name");
        if (name == null || !StretchedWindows.Contains(name) || window.Attribute(DoneAttribute) != null)
            return;
        try
        {
            int oldWidth;
            if (!TryInt((string)window.Attribute("width"), out oldWidth) || oldWidth <= 0 || oldWidth >= WindowWidth)
                return;
            int delta = WindowWidth - oldWidth;
            window.SetAttributeValue("width", WindowWidth.ToString());
            foreach (XElement child in window.Elements())
                Process(child, 0, oldWidth, delta);
            if (name == "windowBackpack")
                ApplyBackpackHeight(window);
            window.SetAttributeValue(DoneAttribute, "true");
        }
        catch (Exception ex)
        {
            Log.Warning("[CATUI][Widthwise] Layout skipped for " + name + ": " + ex.Message);
        }
    }

    private static void ApplyBackpackHeight(XElement window)
    {
        int content = ContentHeight;
        window.SetAttributeValue("height", (HeaderHeight + content).ToString());
        foreach (XElement rect in window.Elements("rect"))
        {
            if ((string)rect.Attribute("name") == "content")
            {
                rect.SetAttributeValue("height", content.ToString());
                break;
            }
        }
    }

    private static void Process(XElement element, int parentLeft, int oldWidth, int delta)
    {
        if (element.Name.LocalName == "grid")
        {
            StretchGrid(element, parentLeft, oldWidth, delta);
            return;
        }

        int x;
        int y;
        string posText = (string)element.Attribute("pos");
        bool hasPos = TryPos(posText, out x, out y);
        if (posText != null && !hasPos)
            return;
        if (!hasPos)
        {
            x = 0;
            y = 0;
        }

        int width;
        string widthText = (string)element.Attribute("width");
        bool hasWidth = TryInt(widthText, out width);
        if (!hasWidth)
        {
            int height;
            hasWidth = TrySize((string)element.Attribute("size"), out width, out height);
        }

        if (!hasWidth)
        {
            if (widthText != null)
                return;
            if (x >= oldWidth / 2 && hasPos)
            {
                Shift(element, x, y, delta);
                return;
            }
            int childLeft = parentLeft + x;
            foreach (XElement child in element.Elements())
                Process(child, childLeft, oldWidth, delta);
            return;
        }

        string pivot = ((string)element.Attribute("pivot") ?? "").ToLowerInvariant();
        int left = x;
        if (pivot.Contains("right"))
            left = x - width;
        else if (pivot == "center" || pivot == "top" || pivot == "bottom")
            left = x - width / 2;
        int absLeft = parentLeft + left;
        int absRight = absLeft + width;

        if (absRight >= oldWidth - Tolerance && width >= MinStretchWidth && absLeft < oldWidth * 3 / 5)
        {
            element.SetAttributeValue("width", (width + delta).ToString());
            if (pivot.Contains("right") && hasPos)
                element.SetAttributeValue("pos", (x + delta).ToString(CultureInfo.InvariantCulture) + "," + y.ToString(CultureInfo.InvariantCulture));
            foreach (XElement child in element.Elements())
                Process(child, absLeft, oldWidth, delta);
            return;
        }

        if (absLeft >= oldWidth / 2)
            Shift(element, x, y, delta);
    }

    private static void StretchGrid(XElement grid, int parentLeft, int oldWidth, int delta)
    {
        int x;
        int y;
        string posText = (string)grid.Attribute("pos");
        if (!TryPos(posText, out x, out y))
        {
            if (posText != null)
                return;
            x = 0;
            y = 0;
        }
        int width;
        int cellWidth;
        int cols;
        if (!TryInt((string)grid.Attribute("width"), out width) || !TryInt((string)grid.Attribute("cell_width"), out cellWidth))
            return;
        if (!TryInt((string)grid.Attribute("cols"), out cols))
            cols = 1;
        int absLeft = parentLeft + x;
        if (cols != 1 || absLeft + width < oldWidth - Tolerance || width < MinStretchWidth)
        {
            if (absLeft >= oldWidth / 2)
                Shift(grid, x, y, delta);
            return;
        }
        grid.SetAttributeValue("width", (width + delta).ToString());
        grid.SetAttributeValue("cell_width", (cellWidth + delta).ToString());
    }

    private static void Shift(XElement element, int x, int y, int delta)
    {
        element.SetAttributeValue("pos", (x + delta).ToString(CultureInfo.InvariantCulture) + "," + y.ToString(CultureInfo.InvariantCulture));
    }

    private static bool TryInt(string text, out int value)
    {
        value = 0;
        if (string.IsNullOrEmpty(text))
            return false;
        return int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }

    private static bool TryPos(string text, out int x, out int y)
    {
        x = 0;
        y = 0;
        if (string.IsNullOrEmpty(text))
            return false;
        string[] parts = text.Split(',');
        if (parts.Length != 2)
            return false;
        return TryInt(parts[0], out x) && TryInt(parts[1], out y);
    }

    private static bool TrySize(string text, out int width, out int height)
    {
        return TryPos(text, out width, out height);
    }
}
