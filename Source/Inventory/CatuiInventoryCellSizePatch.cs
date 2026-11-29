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
    private const int DefaultPhysicalSlots = 96;
    private static int GridWidth = 603;
    private static int GridHeight = 340;
    private static int MaxSlots;
    private static int MaxCell = 67;
    private static int ViewHeight;
    private static bool ForceAuto;
    private static bool FitMax;
    private static bool loaded;
    private static string mode = "AUTO";
    private static int lastObservedCapacity = -1;
    private static bool warnedGridMissing;
    private static int gridCell = -1;
    private static int gridColumns = -1;

    [HarmonyPrefix]
    [HarmonyPriority(Priority.First)]
    public static void ApplyCellSize(XElement _node)
    {
        if (_node == null)
            return;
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

        ReadLayoutOverrides(_node);

        int cell;
        int columns;
        int capacity = GetCapacity();
        bool isAuto = mode == "AUTO" || ForceAuto;
        if (isAuto)
        {
            if (capacity < 1)
                capacity = Math.Max(DefaultPhysicalSlots, MaxSlots);
            ChooseLayout(capacity, out cell, out columns);
        }
        else
        {
            int target = mode == "56" ? 56 : 67;
            columns = Math.Max(1, (int)Math.Round((double)GridWidth / target));
            cell = Math.Max(1, GridWidth / columns);
        }

        string value = cell.ToString();
        _node.SetAttributeValue("cell_width", value);
        _node.SetAttributeValue("cell_height", value);
        _node.SetAttributeValue("cols", columns.ToString());
        int controllerSlots = Math.Max(capacity, MaxSlots);
        if (isAuto || MaxSlots > 0)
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
            if (mode != "56" && mode != "67")
                return;

            XElement grid = null;
            foreach (XElement element in window.Descendants("grid"))
            {
                if ((string)element.Attribute("name") == "inventory")
                {
                    grid = element;
                    break;
                }
            }
            if (grid == null || grid.Attribute("catui_grid_width") != null || grid.Attribute("catui_force_auto") != null)
                return;

            XElement scrollbar = null;
            foreach (XElement element in window.Descendants("defaultscrollbar"))
            {
                scrollbar = element;
                break;
            }
            if (scrollbar == null)
                return;

            int width = 603 - FixedScrollbarWidth;
            grid.SetAttributeValue("catui_grid_width", width.ToString());
            scrollbar.SetAttributeValue("pos", width + ",0");
            bool theme = CatuiUiStyle.ThemeEnabled;
            scrollbar.SetAttributeValue("thumb_color_hover", "[hoverColor]");
            scrollbar.SetAttributeValue("thumb_color_active", theme ? "160,160,160,230" : "[white]");
            scrollbar.SetAttributeValue("thumb_color_inactive", theme ? "88,88,88,200" : "[darkGrey]");
            scrollbar.SetAttributeValue("border_color_active", theme ? "0,0,0,0" : "[black]");
            scrollbar.SetAttributeValue("border_color_inactive", theme ? "0,0,0,0" : "[black]");
            scrollbar.SetAttributeValue("background_color_active", theme ? "0,0,0,171" : "[mediumGrey]");
            scrollbar.SetAttributeValue("background_color_inactive", theme ? "0,0,0,171" : "[mediumGrey]");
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
        XAttribute slots = grid.Attribute("catui_max_slots");
        if (slots != null)
        {
            if (int.TryParse(slots.Value, out value) && value > 0)
                MaxSlots = value;
            slots.Remove();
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
            object player = GameManager.Instance.World.GetPrimaryPlayer();
            if (player == null)
                return -1;
            object bag = ReadMember(player, "bag");
            if (bag == null)
                return -1;
            Array slots = ReadMember(bag, "slots") as Array;
            return slots == null ? -1 : slots.Length;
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
        if (mode != "AUTO" && !ForceAuto)
        {
            if (gridColumns > 0 && gridCell > 0)
                UpdateScrollbar(backpack, ((capacity + gridColumns - 1) / gridColumns) * gridCell <= VisibleHeight);
            return;
        }
        if (capacity == lastObservedCapacity && gridCell > 0)
            return;
        int cell, columns;
        ChooseLayout(capacity, out cell, out columns);
        if (cell == gridCell && columns == gridColumns)
        {
            lastObservedCapacity = capacity;
            UpdateScrollbar(backpack, ((capacity + columns - 1) / columns) * cell <= VisibleHeight);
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

            Array stacks = ReadMember(backpack, "itemControllers") as Array;
            if (stacks == null || stacks.Length == 0)
            {
                Log.Warning("[CATUI][Inventory] AUTO: item controllers not ready.");
                return;
            }

            float factor = (float)cell / previousCell;
            var visited = new HashSet<XUiView>();
            foreach (object element in stacks)
            {
                XUiController stack = element as XUiController;
                if (stack != null)
                    ResizeController(stack, factor, visited);
            }

            view.Columns = columns;
            view.Rows = (capacity + columns - 1) / columns;
            view.CellWidth = cell;
            view.CellHeight = cell;

            object uiGrid = ReadMember(view, "grid");
            if (uiGrid != null)
            {
                WriteMember(uiGrid, "maxPerLine", columns);
                WriteMember(uiGrid, "cellWidth", (float)cell);
                WriteMember(uiGrid, "cellHeight", (float)cell);
                MethodInfo reposition = uiGrid.GetType().GetMethod("Reposition", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                if (reposition != null)
                    reposition.Invoke(uiGrid, null);
            }
            gridCell = cell;
            gridColumns = columns;
            lastObservedCapacity = capacity;
            UpdateScrollbar(backpack, view.Rows * cell <= VisibleHeight);
        }
        catch (Exception ex)
        {
            Log.Warning("[CATUI][Inventory] AUTO: view resize failed: " + ex.GetType().Name + ": " + ex.Message);
        }
    }

    private static XUiV_Grid FindInventoryGrid(XUiC_Backpack backpack)
    {
        var checkedControllers = new HashSet<XUiController>();
        XUiController root = backpack;
        for (int i = 0; i < 12 && root != null; i++)
        {
            XUiV_Grid direct = FindGridRecursive(root, checkedControllers);
            if (direct != null)
                return direct;
            root = ReadMember(root, "Parent") as XUiController;

        }

        object scroll = ReadMember(backpack, "scrollView");
        XUiV_Grid fromScroll = FindGridInViewTree(scroll, new HashSet<object>(), 0);
        if (fromScroll != null)
            return fromScroll;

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

    private static XUiV_Grid FindGridInViewTree(object source, HashSet<object> visited, int depth)
    {
        if (source == null || depth > 8 || !visited.Add(source))
            return null;
        XUiV_Grid grid = source as XUiV_Grid;
        if (grid != null && string.Equals(grid.ID, "inventory", StringComparison.OrdinalIgnoreCase))
            return grid;

        string[] names = { "Children", "children", "Views", "views", "Content", "content", "ViewComponent", "viewComponent" };
        foreach (string name in names)
        {
            object value;
            try { value = ReadMember(source, name); }
            catch { continue; }
            if (value == null || ReferenceEquals(value, source))
                continue;
            IEnumerable items = value as IEnumerable;
            if (items != null && !(value is string))
            {
                foreach (object item in items)
                {
                    XUiV_Grid result = FindGridInViewTree(item, visited, depth + 1);
                    if (result != null)
                        return result;
                }
            }
            else
            {
                XUiV_Grid result = FindGridInViewTree(value, visited, depth + 1);
                if (result != null)
                    return result;
            }
        }
        return null;
    }

    private static string DescribeController(XUiController controller)
    {
        if (controller == null)
            return "null";
        XUiView view = controller.ViewComponent;
        object parent = ReadMember(controller, "Parent") ?? ReadMember(controller, "parent");
        return controller.GetType().Name + ", view=" + (view == null ? "null" : view.GetType().Name + ":" + view.ID) +
            ", children=" + (controller.Children == null ? -1 : controller.Children.Count) +
            ", parent=" + (parent == null ? "null" : parent.GetType().Name);
    }

    private static int VisibleHeight
    {
        get { return ViewHeight > 0 ? ViewHeight : GridHeight; }
    }

    private static void UpdateScrollbar(XUiC_Backpack backpack, bool fits)
    {
        try
        {
            object scrollView = ReadMember(backpack, "scrollView");
            if (scrollView == null)
                return;
            object scrollBar = ReadMember(scrollView, "scrollBar");
            UnityEngine.Component component = scrollBar as UnityEngine.Component;
            if (component != null)
                component.gameObject.SetActive(!fits);
        }
        catch (Exception ex)
        {
            Log.Warning("[CATUI][Inventory] AUTO: scrollbar control skipped: " + ex.Message);
        }
    }

    private static void ResizeController(XUiController controller, float factor, HashSet<XUiView> visited)
    {
        XUiView view = controller.ViewComponent;
        if (view != null && visited.Add(view))
        {
            ResizeVectorProperty(view, "Size", factor);
            ResizeVectorProperty(view, "Position", factor);
        }
        foreach (XUiController child in controller.Children)
            ResizeController(child, factor, visited);
    }

    private static void ResizeVectorProperty(object view, string propertyName, float factor)
    {
        PropertyInfo property = view.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        if (property == null || !property.CanRead || !property.CanWrite)
            return;
        object vector = property.GetValue(view, null);
        if (vector == null)
            return;
        object xObj = ReadMember(vector, "x");
        object yObj = ReadMember(vector, "y");
        if (xObj == null || yObj == null)
            return;
        int x = (int)Math.Round(Convert.ToSingle(xObj) * factor);
        int y = (int)Math.Round(Convert.ToSingle(yObj) * factor);
        object replacement = Activator.CreateInstance(property.PropertyType, x, y);
        property.SetValue(view, replacement, null);
    }

    private static bool WriteMember(object source, string name, object value)
    {
        for (Type t = source.GetType(); t != null; t = t.BaseType)
        {
            FieldInfo field = t.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (field != null)
            {
                field.SetValue(source, value);
                return true;
            }
            PropertyInfo property = t.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (property != null && property.CanWrite)
            {
                property.SetValue(source, value, null);
                return true;
            }
        }
        return false;
    }

    private static object ReadMember(object source, string name)
    {
        for (Type t = source.GetType(); t != null; t = t.BaseType)
        {
            FieldInfo field = t.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (field != null)
                return field.GetValue(source);
            PropertyInfo property = t.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (property != null && property.GetIndexParameters().Length == 0)
                return property.GetValue(source, null);
        }
        return null;
    }

    private static void LoadSetting()
    {
        loaded = true;
        string selected = null;
        try
        {
            string path = Path.Combine(GameIO.GetUserGameDataDir(), "Gears", "ModSettings.xml");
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
                        selected = ReadSetting(mod);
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
                        selected = ReadSetting(global);
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[CATUI][Inventory] Default setting failed: " + ex.Message);
            }
        }
        selected = selected == null ? "AUTO" : selected.Trim().ToUpperInvariant();
        mode = selected == "56" || selected == "67" ? selected : "AUTO";
    }

    private static string ReadSetting(XElement root)
    {
        foreach (XElement tab in root.Elements("Tab"))
            foreach (XElement category in tab.Elements("Category"))
                foreach (XElement setting in category.Elements())
                    if ((string)setting.Attribute("name") == SettingName)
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
