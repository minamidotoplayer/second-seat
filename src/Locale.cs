using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security;
using System.Text.RegularExpressions;
using Microsoft.Win32;

// UI only. Keep the profile, protocol, hardware names and logs language-neutral.
static partial class L10n
{
    const string Preferences = @"Software\Second Seat";
    static readonly Dictionary<string,string[]> words = new Dictionary<string,string[]>(StringComparer.Ordinal);
    static volatile string code = "en";
    internal static string Code { get {return code;} }
    internal static bool Zh { get {return code=="zh-CN";} }
    internal static string FontName(string original) { return Zh ? "Microsoft YaHei UI" : original; }

    static L10n()
    {
        AddSetup(); AddDesign(); AddControl(); AddTray();
        Reload();
    }

    static void Add(string en,string ru,string zh)
    {
        words.Add(en,new[]{ru,zh});
    }

    static string Normalize(string language)
    {
        switch(language) {
            case "ru": return "ru";
            case "zh-Hans": case "zh-CN": return "zh-CN";
            default: return "en";
        }
    }

    internal static bool Reload()
    {
        string language=null;
        try {
            using(var key=Registry.CurrentUser.OpenSubKey(Preferences))
                if(key!=null) language=key.GetValue("Language") as string;
        } catch(SecurityException) {return false;}
          catch(UnauthorizedAccessException) {return false;}
          catch(IOException) {return false;}
        var before=code;
        code=Normalize(language);
        return before!=code;
    }

    // Preview and tests never write a user preference.
    internal static bool Select(string language,bool persist)
    {
        code=Normalize(language);
        if(!persist)return true;
        try {
            using(var key=Registry.CurrentUser.CreateSubKey(Preferences)) {
                if(key==null)return false;
                key.SetValue("Language",code,RegistryValueKind.String);
            }
            return true;
        } catch(SecurityException) {return false;}
          catch(UnauthorizedAccessException) {return false;}
          catch(IOException) {return false;}
    }

    internal static string T(string english)
    {
        var current=code;
        string[] pair;
        return current=="en" || string.IsNullOrEmpty(english) || !words.TryGetValue(english,out pair)
            ? english : pair[current=="ru" ? 0 : 1];
    }
    internal static string F(string english,params object[] values)
    {
        return string.Format(CultureInfo.CurrentCulture,T(english),values);
    }

    // Expand known variable messages only at the UI boundary. Arguments such as
    // account names and USB IDs are kept verbatim, even if they look like keys.
    static readonly List<KeyValuePair<Regex,string>> patterns=new List<KeyValuePair<Regex,string>>();
    static void Pattern(string english,string ru,string zh)
    {
        Add(english,ru,zh);
        var pattern=Regex.Escape(english).Replace(@"\{0}","(.+?)").Replace(@"\{1}","(.+?)");
        patterns.Add(new KeyValuePair<Regex,string>(new Regex(@"\A"+pattern+@"\z",RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(50)),english));
    }
    internal static string Status(string english)
    {
        if(code=="en" || string.IsNullOrEmpty(english))return english;
        if(words.ContainsKey(english))return T(english);
        var open=Regex.Match(english,@"^(\d+) Hz · (\d\d?:\d\d)(?: · (.+))?$");
        if(open.Success)return F("{0} Hz",open.Groups[1].Value)+" · "+open.Groups[2].Value+
            (open.Groups[3].Success ? " · "+Status(open.Groups[3].Value) : "");
        foreach(var p in patterns) {
            Match match;
            try {match=p.Key.Match(english);}
            catch(RegexMatchTimeoutException) {return english;}
            if(match.Success)return F(p.Value,match.Groups[1].Value,match.Groups[2].Value);
        }
        return english;
    }
}
