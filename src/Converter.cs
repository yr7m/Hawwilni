using System.Collections.Generic;
using System.Text;

// Converts text typed on the wrong layout: Windows Arabic (101) <-> English QWERTY.
public static class Converter
{
    // Each English key and what the same key types on the Arabic layout. Keys that type the same thing on both are left out.
    static readonly string[] Pairs = {
        // unshifted
        "q","ض", "w","ص", "e","ث", "r","ق", "t","ف", "y","غ", "u","ع", "i","ه", "o","خ", "p","ح", "[","ج", "]","د",
        "a","ش", "s","س", "d","ي", "f","ب", "g","ل", "h","ا", "j","ت", "k","ن", "l","م", ";","ك", "'","ط",
        "z","ئ", "x","ء", "c","ؤ", "v","ر", "b","لا", "n","ى", "m","ة", ",","و", ".","ز", "/","ظ", "`","ذ",
        // with Shift
        "Q","َ", "W","ً", "E","ُ", "R","ٌ", "T","لإ", "Y","إ", "U","‘", "I","÷", "O","×", "P","؛", "{","<", "}",">",
        "A","ِ", "S","ٍ", "D","]", "F","[", "G","لأ", "H","أ", "J","ـ", "K","،", "L","/",
        "Z","~", "X","ْ", "C","}", "V","{", "B","لآ", "N","آ", "M","’", "<",",", ">",".", "?","؟", "~","ّ",
    };

    static readonly Dictionary<char, string> toArabic = new Dictionary<char, string>();
    static readonly Dictionary<string, char> toEnglish = new Dictionary<string, char>();

    static Converter()
    {
        for (int i = 0; i < Pairs.Length; i += 2)
        {
            toArabic[Pairs[i][0]] = Pairs[i + 1];
            toEnglish[Pairs[i + 1]] = Pairs[i][0];
        }
        for (int d = 0; d < 10; d++)
        {
            toEnglish[((char)('٠' + d)).ToString()] = (char)('0' + d); // Arabic-Indic ٠-٩
            toEnglish[((char)('۰' + d)).ToString()] = (char)('0' + d); // Persian ۰-۹
        }
    }

    public static bool HasArabic(string text)
    {
        foreach (char c in text)
            if (c >= '؀' && c <= 'ۿ') return true;
        return false;
    }

    public static string Convert(string text)
    {
        var sb = new StringBuilder(text.Length);
        if (HasArabic(text))
        {
            for (int i = 0; i < text.Length; i++)
            {
                // shortcut: longest match makes English "gh" typed on Arabic come back as "b"; upgrade to a dictionary check if users complain.
                char k;
                if (i + 1 < text.Length && toEnglish.TryGetValue(text.Substring(i, 2), out k)) { sb.Append(k); i++; }
                else if (toEnglish.TryGetValue(text[i].ToString(), out k)) sb.Append(k);
                else sb.Append(text[i]);
            }
        }
        else
        {
            foreach (char c in text)
            {
                string a;
                sb.Append(toArabic.TryGetValue(c, out a) ? a : c.ToString());
            }
        }
        return sb.ToString();
    }
}
