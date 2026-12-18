using System;
using System.Globalization;

internal static class L {
    public static bool Chinese = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh";
    public static string T(string zh, string en) { return Chinese ? zh : en; }

    public static string[] Options(string[] args) {
        if (args.Length == 0 || (args[0] != "--zh" && args[0] != "--en")) return args;
        Chinese = args[0] == "--zh";
        var result = new string[args.Length-1];
        Array.Copy(args,1,result,0,result.Length);
        return result;
    }
}
