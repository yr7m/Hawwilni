using System;
using System.Collections.Generic;

static class ConverterTests
{
    static int failures;

    static void Eq(string input, string expected)
    {
        string actual = Converter.Convert(input);
        if (actual != expected)
        {
            failures++;
            Console.WriteLine("FAIL: Convert(\"" + input + "\") = \"" + actual + "\", expected \"" + expected + "\"");
        }
    }

    // Simulates typing the given US keys on a layout: arabic=true types what the Arabic layout gives for each key.
    static List<WordTracker.Stroke> Type(string keys, bool arabic)
    {
        var s = new List<WordTracker.Stroke>();
        foreach (char k in keys) WordTracker.Add(s, arabic ? Converter.Convert(k.ToString()) : k.ToString(), k);
        return s;
    }

    static void Guess(string typed, string other, bool expected)
    {
        if (LayoutGuess.LooksWrong(typed, other) != expected)
        {
            failures++;
            Console.WriteLine("FAIL: LooksWrong(\"" + typed + "\", \"" + other + "\") should be " + expected);
        }
    }

    static void Hotkey(List<WordTracker.Stroke> s, int expectErase, string expectText)
    {
        int erase; string text;
        bool ok = WordTracker.ConvertLastWord(s, out erase, out text);
        if (!ok || erase != expectErase || text != expectText)
        {
            failures++;
            Console.WriteLine("FAIL: ConvertLastWord -> ok=" + ok + " erase=" + erase + " text=[" + text + "], expected erase=" + expectErase + " text=[" + expectText + "]");
        }
    }

    static int Main()
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        Eq("hello", "اثممخ");
        Eq("اثممخ", "hello");
        Eq("hgsghl", "السلام");
        Eq("السلام", "hgsbl"); // longest match: لا -> b
        Eq("b", "لا");
        Eq("لا", "b");
        Eq("HELLO", "أُ//×"); // each capital is that key with Shift on the Arabic layout
        Eq("Hello", "أثممخ");
        Eq("ab 12\nc", "شلا 12\nؤ");
        Eq("", "");

        // Shift row: tashkeel and symbols
        Eq("QWERASXZ~", "َ" + "ً" + "ُ" + "ٌ" + "ِ" + "ٍ" + "ْ" + "~" + "ّ");
        Eq("Quick", "َعهؤن");
        Eq("َعهؤن", "Quick");
        Eq("UIOP", "‘÷×؛");
        Eq("‘÷×؛", "UIOP");
        Eq("M", "’");
        // Shift keys that give ASCII on the Arabic layout: reversed only inside Arabic text
        Eq("DFLCV{}<>", "][/}{<>,.");
        Eq("ش][/}{<>,.", "aDFLCV{}<>");
        // Arabic-Indic and Persian digits become 0-9
        Eq("ب١٢٣٠", "f1230");
        Eq("ب۱۲۳", "f123");

        // Last typed word converts by the keys pressed, so it round-trips exactly (no لا ambiguity).
        var w = Type("hgsghl", true);          // السلام typed on the Arabic layout
        Hotkey(w, 6, "hgsghl");
        Hotkey(w, 6, "السلام");
        Hotkey(w, 6, "hgsghl");
        Hotkey(Type("night", true), 5, "night"); // ىهلاف: gh must not become b
        var e = Type("hello hgsghl  ", false);  // only the last word, trailing spaces kept
        Hotkey(e, 8, "السلام  ");
        Hotkey(e, 8, "hgsghl  ");
        Hotkey(Type(",dk", false), 3, "وين");    // punctuation keys are letters on the other layout
        var b = Type("b", true);                 // لا is one key; backspace leaves ل (the g key)
        WordTracker.Backspace(b);
        Hotkey(b, 1, "g");
        int er; string tx;
        if (WordTracker.ConvertLastWord(Type("   ", false), out er, out tx)) { failures++; Console.WriteLine("FAIL: spaces only should not convert"); }

        string lw, lo;
        if (!WordTracker.LastWord(Type("hello hgsghl ", false), out lw, out lo) || lw != "hgsghl" || lo != "السلام") { failures++; Console.WriteLine("FAIL: LastWord -> [" + lw + "|" + lo + "]"); }
        if (!WordTracker.LastWord(Type("night ", true), out lw, out lo) || lw != "ىهلاف" || lo != "night") { failures++; Console.WriteLine("FAIL: LastWord arabic -> [" + lw + "|" + lo + "]"); }
        // Wrong-layout hint: only when the typed word is unknown and its other-layout version is a known word.
        Guess("اثممخ", "hello", true);
        Guess("hgsghl", "السلام", true);
        Guess("ىهلاف", "night", true);
        Guess("hello", "اثممخ", false);
        Guess("السلام", "hgsghl", false);
        Guess("شسيب", "asdf", false);      // neither is a word: stay quiet
        Guess("hg;jhf", "الكتاب", true);  // ال + a known word
        Guess("ugd;l", "عليكم", true);
        Guess("ه", "i", false);           // single letters are too short to judge

        // Round trip: every key whose Arabic output contains Arabic letters or marks
        foreach (char k in "qwertyuiop[]asdfghjkl;'zxcvbnm,./`QWERTYUIOPASGHJKXBNM?~")
        {
            string a = Converter.Convert(k.ToString());
            if (Converter.HasArabic(a) || a == "‘" || a == "’" || a == "÷" || a == "×")
                Eq("ش" + a, "a" + k);
        }

        if (failures > 0) { Console.WriteLine(failures + " FAILED"); return 1; }
        Console.WriteLine("ALL PASS");
        return 0;
    }
}
