using NCalc;










[XuiBindingNcalcFunction]
public static class CatuiNcalcFunctions
{
















	[XuiBindingNcalcFunction(0, 1, "CATUI_numprefix")]
	public static void CATUI_numprefix(IBindingNcalc _bindingInstance, FunctionArgs _args, object[] _argv)
	{

		string s = _argv[0]?.ToString() ?? "";

		int value = 0;
		int i = 0;
		while (i < s.Length && char.IsDigit(s[i]))
		{
			value = value * 10 + (s[i] - '0');
			i++;
		}

		_args.Result = i > 0 ? value : 0;
	}
    [XuiBindingNcalcFunction(0, 1, "CATUI_uienabled")]
    public static void CATUI_uienabled(IBindingNcalc binding, FunctionArgs args, object[] argv)
    {
        string key = argv != null && argv.Length > 0 ? argv[0] as string : null;
        args.Result = !string.IsNullOrEmpty(key) && CatuiLiveSettings.GetBool(key);
    }

    [XuiBindingNcalcFunction(0, 2, "CATUI_qualitycolor")]
    public static void CATUI_qualitycolor(IBindingNcalc binding, FunctionArgs args, object[] argv)
    {
        object quality = argv != null && argv.Length > 0 ? argv[0] : null;
        object original = argv != null && argv.Length > 1 ? argv[1] : null;
        args.Result = CatuiVanillaQualityColors.GetDisplayColor(quality, original);
    }
}
