using System;
using System.IO;
using System.Xml.Linq;
using System.Reflection;
using System.Collections.Generic;
using System.Collections;
using HarmonyLib;

[HarmonyPatch(typeof(XUiFromXml), "parseViewComponents")]
public static class CatuiInventoryCellSizePatch
{
    private const string SettingName = "CATUI_InventoryCellSize";
    private const string MinCellSettingName = "CATUI_AdaptiveMinCell";
    private const int MinCellLowest = 30;
    private const int DefaultPhysicalSlots = 96;
    private static int GridWidth = 603;
    private static int GridHeight = 340;
    private static int MaxSlots;
    private static int MaxCell = 67;
    private static int MinCell = 50;
    private const int ScrollTargetCell = 58;
    private const int VanillaColumns = 8;
    private const string AddonModName = "MoreBackpackSlots_CATUI";
    private static int ViewHeight;
    private static bool ForceAuto;
    private static bool FitMax;
    private static bool loaded;
    private static string mode = "VANILLA";
    private static int lastObservedCapacity = -1;
    private static int lastAttemptedCapacity = -1;
    private static int pendingScrollReset;
    private static bool warnedGridMissing;
    private static int gridCell = -1;
    private static int gridColumns = -1;
    private static float stretchCell;

    [HarmonyPrefix]
    [HarmonyPriority(Priority.First)]
    public static void ApplyCellSize(XElement _node)
    {
        if (_node == null)
            return;
        if (_node.Name.LocalName == "window")
            CatuiWidthwiseLayout.Apply(_node);
        if (_node.Name.LocalName == "window" && (string)_node.Attribute("name") == "windowBackpack")
        {
            PrepareFixedScrollbar(_node);
            return;
        }
        if (_node.Name.LocalName != "grid" || (string)_node.Attribute("name") != "inventory")
            return;

        XElement window = null;
        foreach (XElement ancestor in _node.Ancestors())
        {
            if (ancestor.Name.LocalName == "window" && (string)ancestor.Attribute("name") == "windowBackpack")
            {
                window = ancestor;
                break;
            }
        }
        if (window == null)
            return;

        if (!loaded)
            LoadSetting();

        lastObservedCapacity = -1;
        lastAttemptedCapacity = -1;
        ReadLayoutOverrides(_node);

        int cell;
        int columns;
        int capacity = GetCapacity();
        int expectedSlots = Math.Max(Math.Max(DefaultPhysicalSlots, MaxSlots), GetMaxBagSize());
        bool isAuto = !IsFixedMode || ForceAuto;
        if (isAuto)
        {
            if (capacity < 1)
                capacity = expectedSlots;
            bool needsScroll;
            ChooseAutoLayout(capacity, out cell, out columns, out needsScroll);
            stretchCell = needsScroll ? StretchFor(GridWidth - FixedScrollbarWidth, columns, cell) : 0f;
        }
        else
        {
            if (mode == "VANILLA")
            {
                columns = VanillaColumns;
            }
            else if (mode == "WIDTHWISE")
            {
                columns = CatuiWidthwiseLayout.Columns;
            }
            else
            {
                int target = mode == "56" ? 56 : 67;
                columns = Math.Max(1, (int)Math.Round((double)GridWidth / target));
            }
            cell = Math.Max(1, GridWidth / columns);
            stretchCell = ForceAuto ? 0f : StretchFor(GridWidth, columns, cell);
        }

        string value = cell.ToString();
        _node.SetAttributeValue("cell_width", value);
        _node.SetAttributeValue("cell_height", value);
        _node.SetAttributeValue("cols", columns.ToString());
        int controllerSlots = Math.Max(capacity, expectedSlots);
        if (isAuto || MaxSlots > 0 || controllerSlots > DefaultPhysicalSlots)
            _node.SetAttributeValue("rows", ((controllerSlots + columns - 1) / columns).ToString());
        gridCell = cell;
        gridColumns = columns;
        foreach (XElement stack in _node.Descendants("item_stack"))
            stack.SetAttributeValue("cell_size", value);

        XElement scroll = _node.Parent;
        while (scroll != null && scroll.Name.LocalName != "scrollview")
            scroll = scroll.Parent;
        if (scroll != null)
            scroll.SetAttributeValue("showcondition", "onlyifneeded");
    }

    private static void PrepareFixedScrollbar(XElement window)
    {
        try
        {
            if (!loaded)
                LoadSetting();
            bool fixedMode = IsFixedMode;

            XElement grid = null;
            foreach (XElement element in window.Descendants("grid"))
            {
                if ((string)element.Attribute("name") == "inventory")
                {
                    grid = element;
                    break;
                }
            }
            if (grid == null || ForceAuto || grid.Attribute("catui_grid_width") != null || grid.Attribute("catui_force_auto") != null)
                return;

            XElement scrollbar = null;
            foreach (XElement element in window.Descendants("defaultscrollbar"))
            {
                scrollbar = element;
                break;
            }
            if (scrollbar == null)
                return;

            if (mode == "FIT")
                return;
            bool widthwise = mode == "WIDTHWISE";
            int width = (widthwise ? CatuiWidthwiseLayout.WindowWidth : 603) - FixedScrollbarWidth;
            if (fixedMode)
                grid.SetAttributeValue("catui_grid_width", width.ToString());
            if (widthwise)
                grid.SetAttributeValue("catui_grid_height", CatuiWidthwiseLayout.ContentHeight.ToString());
            scrollbar.SetAttributeValue("pos", width + ",0");
            bool theme = CatuiUiStyle.ThemeEnabled;
            scrollbar.SetAttributeValue("thumb_color_hover", "[hoverColor]");
            scrollbar.SetAttributeValue("thumb_color_active", theme ? "160,160,160,230" : "[white]");
            scrollbar.SetAttributeValue("thumb_color_inactive", "[transparent]");
            scrollbar.SetAttributeValue("border_color_active", theme ? "0,0,0,0" : "[black]");
            scrollbar.SetAttributeValue("border_color_inactive", "[transparent]");
            scrollbar.SetAttributeValue("background_color_active", theme ? "0,0,0,171" : "[mediumGrey]");
            scrollbar.SetAttributeValue("background_color_inactive", "[transparent]");
        }
        catch (Exception ex)
        {
            Log.Warning("[CATUI][Inventory] Fixed slot size scrollbar skipped: " + ex.Message);
        }
    }

    private const int FixedScrollbarWidth = 16;

    private static void ChooseLargestLayout(int capacity, out int cell, out int columns)
    {
        int maxColumns = Math.Max(1, Math.Min(capacity, 40));
        int largest = 1;
        for (int c = 1; c <= maxColumns; c++)
        {
            int rows = (capacity + c - 1) / c;
            int side = Math.Min(MaxCell, Math.Min(GridWidth / c, GridHeight / rows));
            if (side > largest)
                largest = side;
        }

        cell = largest;
        columns = Math.Max(1, Math.Min(maxColumns, GridWidth / Math.Max(1, largest)));
        int bestWidth = -1;
        int bestEmpty = int.MaxValue;
        for (int c = 1; c <= maxColumns; c++)
        {
            int rows = (capacity + c - 1) / c;
            int side = Math.Min(MaxCell, Math.Min(GridWidth / c, GridHeight / rows));
            if (side < largest - 2 || side < 1)
                continue;
            int width = c * side;
            int empty = c * rows - capacity;
            if (width > bestWidth || (width == bestWidth && (empty < bestEmpty || (empty == bestEmpty && side > cell))))
            {
                bestWidth = width;
                bestEmpty = empty;
                cell = side;
                columns = c;
            }
        }
    }

    private static void ReadLayoutOverrides(XElement grid)
    {
        int value;
        XAttribute width = grid.Attribute("catui_grid_width");
        if (width != null)
        {
            if (int.TryParse(width.Value, out value) && value > 0)
                GridWidth = value;
            width.Remove();
        }
        XAttribute height = grid.Attribute("catui_grid_height");
        if (height != null)
        {
            if (int.TryParse(height.Value, out value) && value > 0)
                GridHeight = value;
            height.Remove();
        }
        XAttribute forceAuto = grid.Attribute("catui_force_auto");
        if (forceAuto != null)
        {
            bool flag;
            if (bool.TryParse(forceAuto.Value, out flag))
                ForceAuto = flag;
            forceAuto.Remove();
        }
        XAttribute fitMode = grid.Attribute("catui_fit_mode");
        if (fitMode != null)
        {
            FitMax = string.Equals(fitMode.Value, "max", StringComparison.OrdinalIgnoreCase);
            fitMode.Remove();
        }
        XAttribute viewHeight = grid.Attribute("catui_view_height");
        if (viewHeight != null)
        {
            if (int.TryParse(viewHeight.Value, out value) && value > 0)
                ViewHeight = value;
            viewHeight.Remove();
        }
        XAttribute maxCell = grid.Attribute("catui_max_cell");
        if (maxCell != null)
        {
            if (int.TryParse(maxCell.Value, out value) && value > 0)
                MaxCell = value;
            maxCell.Remove();
        }
        XAttribute minCell = grid.Attribute("catui_min_cell");
        if (minCell != null)
        {
            if (int.TryParse(minCell.Value, out value) && value > 0)
                MinCell = value;
            minCell.Remove();
        }
        XAttribute slots = grid.Attribute("catui_max_slots");
        if (slots != null)
        {
            if (int.TryParse(slots.Value, out value) && value > 0)
                MaxSlots = value;
            slots.Remove();
        }
    }

    private static void ChooseAutoLayout(int capacity, out int cell, out int columns, out bool scroll)
    {
        scroll = false;
        ChooseLayout(capacity, out cell, out columns);
        if (FitMax || ForceAuto || mode == "FIT" || cell >= MinCell)
            return;
        int width = Math.Max(1, GridWidth - FixedScrollbarWidth);
        int target = Math.Max(ScrollTargetCell, Math.Min(MaxCell, MinCell));
        columns = Math.Max(1, (int)Math.Round((double)width / target));
        cell = Math.Max(1, width / columns);
        scroll = true;
    }

    private static float StretchFor(int width, int columns, int cell)
    {
        if (columns < 1 || cell < 1)
            return 0f;
        float value = (float)width / columns;
        return value > cell ? value : 0f;
    }

    public static void ApplyStretch(XUiV_Grid view)
    {
        if (stretchCell <= 0f || view == null || view.CellWidth != gridCell || view.Columns != gridColumns)
            return;
        if (!string.Equals(view.ID, "inventory", StringComparison.OrdinalIgnoreCase))
            return;
        try
        {
            XUiController controller = view.Controller;
            bool found = false;
            for (int i = 0; i < 6 && controller != null; i++)
            {
                if (controller is XUiC_Backpack)
                {
                    found = true;
                    break;
                }
                controller = controller.Parent;
            }
            if (!found)
                return;
            UIGrid uiGrid = view.grid;
            if (uiGrid == null)
                return;
            if (Math.Abs(uiGrid.cellWidth - stretchCell) < 0.01f)
                return;
            uiGrid.cellWidth = stretchCell;
            uiGrid.repositionNow = true;
        }
        catch (Exception ex)
        {
            stretchCell = 0f;
            Log.Warning("[CATUI][Inventory] Slot spacing skipped: " + ex.Message);
        }
    }

    private static bool IsFixedMode
    {
        get { return mode == "56" || mode == "67" || mode == "VANILLA" || mode == "WIDTHWISE"; }
    }

    public static bool WidthwiseLayoutActive
    {
        get
        {
            if (!loaded)
                LoadSetting();
            return mode == "WIDTHWISE";
        }
    }

    private static int largeLayoutState = -1;

    public static bool LargeLayoutActive
    {
        get
        {
            if (largeLayoutState < 0)
            {
                if (!loaded)
                    LoadSetting();
                bool active = mode == "LARGE";
                if (active)
                {
                    try
                    {
                        active = !ModManager.ModLoaded(AddonModName);
                    }
                    catch
                    {
                        active = true;
                    }
                }
                largeLayoutState = active ? 1 : 0;
            }
            return largeLayoutState == 1;
        }
    }

    private static int GetMaxBagSize()
    {
        try
        {
            if (EntityClass.list == null)
                return -1;
            EntityClass entityClass;
            if (!EntityClass.list.TryGetValue(EntityClass.FromString("playerMale"), out entityClass) || entityClass == null || entityClass.Properties == null)
                return -1;
            string raw;
            if (!entityClass.Properties.Values.TryGetValue(EntityClass.PropMaxBagSize, out raw))
                return -1;
            int value;
            return int.TryParse(raw, out value) && value > 0 && value <= 2000 ? value : -1;
        }
        catch
        {
            return -1;
        }
    }

    private static void ChooseLayout(int capacity, out int cell, out int columns)
    {
        if (FitMax)
        {
            ChooseLargestLayout(capacity, out cell, out columns);
            return;
        }
        int maxColumns = Math.Min(capacity, 40);
        long bestArea = -1;
        int largestEligibleCell = 1;
        for (int c = 1; c <= maxColumns; c++)
        {
            int rows = (capacity + c - 1) / c;
            int side = Math.Min(MaxCell, Math.Min(GridWidth / c, GridHeight / rows));
            if (side < 1)
                continue;
            long area = (long)c * rows * side * side;
            if (area > bestArea)
                bestArea = area;
        }

        for (int c = 1; c <= maxColumns; c++)
        {
            int rows = (capacity + c - 1) / c;
            int side = Math.Min(MaxCell, Math.Min(GridWidth / c, GridHeight / rows));
            if (side < 1)
                continue;
            long area = (long)c * rows * side * side;
            if (area * 100 >= bestArea * 88 && side > largestEligibleCell)
                largestEligibleCell = side;
        }

        cell = 32;
        columns = 17;
        int bestWidth = -1;
        long selectedArea = -1;
        for (int c = 1; c <= maxColumns; c++)
        {
            int rows = (capacity + c - 1) / c;
            int side = Math.Min(MaxCell, Math.Min(GridWidth / c, GridHeight / rows));
            if (side < 1)
                continue;
            long area = (long)c * rows * side * side;
            if (area * 100 < bestArea * 88 || side * 100 < largestEligibleCell * 95)
                continue;
            int width = c * side;
            if (width > bestWidth || (width == bestWidth && (area > selectedArea || (area == selectedArea && side > cell))))
            {
                bestWidth = width;
                selectedArea = area;
                cell = side;
                columns = c;
            }
        }
    }

    private static int GetCapacity()
    {
        try
        {
            if (GameManager.Instance == null || GameManager.Instance.World == null)
                return -1;
            EntityPlayerLocal player = GameManager.Instance.World.GetPrimaryPlayer();
            if (player == null || player.bag == null)
                return -1;
            int count = player.bag.SlotCount;
            return count > 0 ? count : -1;
        }
        catch
        {
            return -1;
        }
    }

    public static void ObserveCapacity(XUiC_Backpack backpack)
    {
        if (!loaded)
            LoadSetting();
        if (backpack == null)
            return;

        int capacity = backpack.BackpackSlots;
        if (capacity < 1)
            return;
        if (IsFixedMode && !ForceAuto)
        {
            lastObservedCapacity = capacity;
            if (gridColumns > 0 && gridCell > 0)
            {
                bool fits = ((capacity + gridColumns - 1) / gridColumns) * gridCell <= VisibleHeight;
                float wanted = StretchFor(fits ? GridWidth + FixedScrollbarWidth : GridWidth, gridColumns, gridCell);
                if (Math.Abs(wanted - stretchCell) > 0.01f)
                {
                    stretchCell = wanted;
                    XUiV_Grid view = FindInventoryGrid(backpack);
                    if (view != null)
                    {
                        if (stretchCell > 0f)
                            ApplyStretch(view);
                        else
                        {
                            UIGrid uiGrid = view.grid;
                            if (uiGrid != null)
                            {
                                uiGrid.cellWidth = gridCell;
                                uiGrid.repositionNow = true;
                            }
                        }
                    }
                }
                UpdateScrollbar(backpack, fits);
            }
            return;
        }
        if (capacity == lastObservedCapacity && gridCell > 0)
            return;
        int cell, columns;
        bool scroll;
        ChooseAutoLayout(capacity, out cell, out columns, out scroll);
        stretchCell = scroll ? StretchFor(GridWidth - FixedScrollbarWidth, columns, cell) : 0f;
        if (cell == gridCell && columns == gridColumns)
        {
            lastObservedCapacity = capacity;
            UpdateScrollbar(backpack, !scroll && ((capacity + columns - 1) / columns) * cell <= VisibleHeight);
            return;
        }

        try
        {
            XUiV_Grid view = FindInventoryGrid(backpack);
            if (view == null)
            {
                if (!warnedGridMissing)
                {
                    warnedGridMissing = true;
                    Log.Warning("[CATUI][Inventory] AUTO: backpack grid view unavailable. Root=" + DescribeController(backpack));
                }
                return;
            }

            warnedGridMissing = false;
            int previousCell = view.CellWidth;
            if (previousCell < 1)
                previousCell = gridCell;
            if (previousCell < 1)
                return;

            XUiC_ItemStack[] stacks = backpack.itemControllers;
            if (stacks == null || stacks.Length == 0)
            {
                Log.Warning("[CATUI][Inventory] AUTO: item controllers not ready.");
                return;
            }

            float factor = (float)cell / previousCell;
            var visited = new HashSet<XUiView>();
            foreach (XUiC_ItemStack stack in stacks)
            {
                if (stack != null)
                    ResizeController(stack, factor, visited);
            }

            view.Columns = columns;
            view.Rows = (capacity + columns - 1) / columns;
            view.CellWidth = cell;
            view.CellHeight = cell;

            UIGrid uiGrid = view.grid;
            if (uiGrid != null)
            {
                uiGrid.maxPerLine = columns;
                uiGrid.cellWidth = stretchCell > 0f ? stretchCell : cell;
                uiGrid.cellHeight = cell;
                uiGrid.Reposition();
            }
            gridCell = cell;
            gridColumns = columns;
            lastObservedCapacity = capacity;
            ResetScrollView(view);
            pendingScrollReset = 3;
            UpdateScrollbar(backpack, !scroll && ((capacity + columns - 1) / columns) * cell <= VisibleHeight);
        }
        catch (Exception ex)
        {
            Log.Warning("[CATUI][Inventory] AUTO: view resize failed: " + ex.GetType().Name + ": " + ex.Message);
        }
    }

    public static void CheckCapacity(XUiC_Backpack backpack)
    {
        if (backpack == null)
            return;
        if (pendingScrollReset > 0 && --pendingScrollReset == 0)
            ResetScrollView(FindInventoryGrid(backpack));
        int capacity = backpack.BackpackSlots;
        if (capacity == lastObservedCapacity || capacity == lastAttemptedCapacity)
            return;
        lastAttemptedCapacity = capacity;
        ObserveCapacity(backpack);
    }

    private static XUiC_Backpack cachedBackpack;
    private static XUiV_Grid cachedGrid;
    private static XUiV_ScrollBar cachedBar;

    private static XUiV_Grid FindInventoryGrid(XUiC_Backpack backpack)
    {
        if (backpack == null)
            return null;
        if (ReferenceEquals(backpack, cachedBackpack) && cachedGrid != null)
            return cachedGrid;
        var checkedControllers = new HashSet<XUiController>();
        XUiController root = backpack;
        for (int i = 0; i < 12 && root != null; i++)
        {
            XUiV_Grid direct = FindGridRecursive(root, checkedControllers);
            if (direct != null)
            {
                if (!ReferenceEquals(backpack, cachedBackpack))
                    cachedBar = null;
                cachedBackpack = backpack;
                cachedGrid = direct;
                return direct;
            }
            root = root.Parent;
        }
        return null;
    }

    private static XUiV_Grid FindGridRecursive(XUiController controller, HashSet<XUiController> visited)
    {
        if (controller == null || !visited.Add(controller))
            return null;

        XUiV_Grid candidate = controller.ViewComponent as XUiV_Grid;
        if (candidate != null && string.Equals(candidate.ID, "inventory", StringComparison.OrdinalIgnoreCase))
            return candidate;

        var children = controller.Children;
        if (children != null)
            foreach (XUiController child in children)
            {
                XUiV_Grid result = FindGridRecursive(child, visited);
                if (result != null)
                    return result;
            }
        return null;
    }

    private static string DescribeController(XUiController controller)
    {
        if (controller == null)
            return "null";
        XUiView view = controller.ViewComponent;
        XUiController parent = controller.Parent;
        return controller.GetType().Name + ", view=" + (view == null ? "null" : view.GetType().Name + ":" + view.ID) +
            ", children=" + (controller.Children == null ? -1 : controller.Children.Count) +
            ", parent=" + (parent == null ? "null" : parent.GetType().Name);
    }

    private static int VisibleHeight
    {
        get { return ViewHeight > 0 ? ViewHeight : GridHeight; }
    }

    private static bool scrollbarLogged;

    private static void ResetScrollView(XUiV_Grid view)
    {
        if (view == null)
            return;
        try
        {
            XUiController controller = view.Controller;
            for (int i = 0; i < 4 && controller != null; i++)
            {
                XUiV_ScrollView scroll = controller.ViewComponent as XUiV_ScrollView;
                if (scroll != null)
                {
                    scroll.ResetPosition();
                    return;
                }
                controller = controller.Parent;
            }
        }
        catch (Exception ex)
        {
            Log.Warning("[CATUI][Inventory] Scroll reset skipped: " + ex.Message);
        }
    }

    private static void UpdateScrollbar(XUiC_Backpack backpack, bool fits)
    {
        try
        {
            XUiV_ScrollBar bar;
            if (ReferenceEquals(backpack, cachedBackpack) && cachedBar != null)
                bar = cachedBar;
            else
            {
                bar = FindScrollbar(backpack, 0);
                if (bar != null)
                {
                    if (!ReferenceEquals(backpack, cachedBackpack))
                        cachedGrid = null;
                    cachedBackpack = backpack;
                    cachedBar = bar;
                }
            }
            if (!scrollbarLogged)
            {
                scrollbarLogged = true;
                Log.Out("[CATUI][Inventory] Scrollbar " + (bar == null ? "not found" : "found") + ", mode=" + mode + ", fits=" + fits);
            }
            if (bar == null)
                return;
            UnityEngine.Color32 clear = new UnityEngine.Color32(0, 0, 0, 0);
            bar.ThumbColorInactive = clear;
            bar.BorderColorInactive = clear;
            bar.BackgroundColorInactive = clear;
            if (bar.IsVisible == fits)
                bar.IsVisible = !fits;
        }
        catch (Exception ex)
        {
            Log.Warning("[CATUI][Inventory] Scrollbar control skipped: " + ex.Message);
        }
    }

    private static XUiV_ScrollBar FindScrollbar(XUiController controller, int depth)
    {
        if (controller == null || depth > 8)
            return null;
        XUiV_ScrollBar bar = controller.ViewComponent as XUiV_ScrollBar;
        if (bar != null)
            return bar;
        if (controller.Children == null)
            return null;
        foreach (XUiController child in controller.Children)
        {
            bar = FindScrollbar(child, depth + 1);
            if (bar != null)
                return bar;
        }
        return null;
    }

    private static void ResizeController(XUiController controller, float factor, HashSet<XUiView> visited)
    {
        XUiView view = controller.ViewComponent;
        if (view != null && visited.Add(view))
        {
            view.Size = Scale(view.Size, factor);
            view.Position = Scale(view.Position, factor);
        }
        foreach (XUiController child in controller.Children)
            ResizeController(child, factor, visited);
    }

    private static Vector2i Scale(Vector2i value, float factor)
    {
        return new Vector2i((int)Math.Round(value.x * factor), (int)Math.Round(value.y * factor));
    }

    private static void LoadSetting()
    {
        loaded = true;
        string selected = null;
        string minCell = null;
        try
        {
            string path = CatuiSettings.GearsSavedSettingsFilePath;
            if (File.Exists(path))
            {
                XElement root = XDocument.Load(path).Root;
                if (root != null)
                {
                    foreach (XElement mod in root.Elements("Mod"))
                    {
                        string name = (string)mod.Attribute("name");
                        if (name == null || !name.StartsWith("CATUI", StringComparison.OrdinalIgnoreCase))
                            continue;
                        selected = ReadSetting(mod, SettingName);
                        minCell = ReadSetting(mod, MinCellSettingName);
                        if (selected != null)
                            break;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warning("[CATUI][Inventory] Gears setting failed: " + ex.Message);
        }
        if (selected == null)
        {
            try
            {
                string path = CatuiSettings.SettingsFilePath;
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    XElement root = XDocument.Load(path).Root;
                    XElement global = root == null ? null : root.Element("Global");
                    if (global != null)
                    {
                        selected = ReadSetting(global, SettingName);
                        if (minCell == null)
                            minCell = ReadSetting(global, MinCellSettingName);
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[CATUI][Inventory] Default setting failed: " + ex.Message);
            }
        }
        selected = selected == null ? "VANILLA" : selected.Trim().ToUpperInvariant();
        mode = selected == "56" || selected == "67" || selected == "AUTO" || selected == "FIT" || selected == "LARGE" || selected == "WIDTHWISE" ? selected : "VANILLA";
        int parsed;
        if (minCell != null && int.TryParse(minCell.Trim(), out parsed))
            MinCell = Math.Max(MinCellLowest, Math.Min(67, parsed));
    }

    private static string ReadSetting(XElement root, string name)
    {
        foreach (XElement tab in root.Elements("Tab"))
            foreach (XElement category in tab.Elements("Category"))
                foreach (XElement setting in category.Elements())
                    if ((string)setting.Attribute("name") == name)
                        return (string)setting.Attribute("value") ?? (string)setting.Attribute("defaultValue");
        return null;
    }
}

[HarmonyPatch(typeof(XUiC_Backpack), "OnOpen")]
public static class CatuiInventoryAutoCapacityObserver
{
    [HarmonyPostfix]
    public static void OnOpenPostfix(XUiC_Backpack __instance)
    {
        CatuiInventoryCellSizePatch.ObserveCapacity(__instance);
    }
}

[HarmonyPatch(typeof(XUiC_Backpack), "RefreshBackpackSlots")]
public static class CatuiInventoryAutoRefreshObserver
{
    [HarmonyPostfix]
    public static void OnRefreshPostfix(XUiC_Backpack __instance)
    {
        CatuiInventoryCellSizePatch.ObserveCapacity(__instance);
    }
}

[HarmonyPatch(typeof(XUiC_Backpack), "Update")]
public static class CatuiInventoryAutoUpdateObserver
{
    [HarmonyPostfix]
    public static void OnUpdatePostfix(XUiC_Backpack __instance)
    {
        CatuiInventoryCellSizePatch.CheckCapacity(__instance);
    }
}

[HarmonyPatch(typeof(XUiV_Grid), "updateData")]
public static class CatuiInventoryGridStretchPatch
{
    [HarmonyPostfix]
    public static void Postfix(XUiV_Grid __instance)
    {
        CatuiInventoryCellSizePatch.ApplyStretch(__instance);
    }
}
