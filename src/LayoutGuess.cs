using System;
using System.Collections.Generic;

// Decides, conservatively, whether a finished word was typed on the wrong layout: the typed word is not a
// known word, but the same keys on the other layout give one. Silent whenever unsure.
public static class LayoutGuess
{
    // shortcut: a few hundred common words; rare words never trigger the hint. Grow the lists if it stays quiet too often.
    static readonly HashSet<string> English = new HashSet<string>((
        "the be to of and a in that have i it for not on with he as you do at this but his by from they we say her she or an " +
        "will my one all would there their what so up out if about who get which go me when make can like time no just him know " +
        "take people into year your good some could them see other than then now look only come its over think also back after " +
        "use two how our work first well way even new want because any these give day most us is are was were has had been am " +
        "did does done said very more much many here why where yes hello hi hey thanks thank please ok okay sorry love great world " +
        "name home today tomorrow yesterday game games play free best help need going really right still too let man life night " +
        "morning good bad nice cool fun friend friends school class test what's im dont cant wont didnt lol bro man guys team " +
        "phone call email send message chat video music movie food water money car house room open close start stop next last " +
        "never always every something nothing everything someone again same big small long little old young high low left right " +
        "down off before under while each both few own why should must may might shall being having doing made found told asked " +
        "app file code windows computer keyboard english arabic language word words text write read type copy paste click " +
        "yeah nope sure fine wait done ready later soon maybe probably welcome bye see you").Split(' '));

    static readonly HashSet<string> Arabic = new HashSet<string>((
        "في من على إلى الى عن مع أن ان إن لا ما لم لن قد هذا هذه ذلك تلك التي الذي الذين هو هي هم أنا انا أنت انت انتي نحن " +
        "كان كانت يكون كل بعد قبل عند عندي عندك عنده ثم أو او إذا اذا لو كيف ماذا لماذا ليش متى وين أين اين ايش وش شو هل " +
        "نعم لا السلام سلام عليكم مرحبا مرحبه اهلا أهلا هلا حياك شكرا مشكور الله والله يا بس لكن يعني طيب زين تمام حلو " +
        "اليوم بكرة بكره امس أمس الحين الان الآن وقت ساعة شي شيء واحد ثاني ثلاث كثير شوي مره مرة صباح مساء الخير خير " +
        "اخوي أخوي اخي أخي صديقي صاحبي البيت بيت سيارة شغل دوام عمل كلام حب قلبي ابي أبي ابغى أبغى اريد أريد ابغا تبي تبغى " +
        "روح تعال جيت رحت قلت قال قالت شفت اشوف يقول كتاب الكتاب مدرسة جامعة اختبار درس كيفك كيف حالك الحمد لله " +
        "ان شاء انشاء إن ماشاء ما شاء تبارك صح خطأ غلط فيه فيها له لها لي لك منه منها عليه عليها هنا هناك كذا هكذا " +
        "اول أول آخر اخر جديد كبير صغير حلوة زينة يوم ليل نهار أسبوع اسبوع شهر سنة عربي انجليزي انقليزي لغة كلمة " +
        "برنامج جهاز كمبيوتر لابتوب جوال تلفون رسالة اتصال لعبة العب نلعب نروح مافي ما في ابدا أبدا دايم دائما").Split(' '));

    public static bool LooksWrong(string typed, string other)
    {
        if (typed.Length < 2 || other.Length < 2) return false;
        bool typedArabic = Converter.HasArabic(typed);
        return typedArabic
            ? !IsArabic(typed) && IsEnglish(other)
            : !IsEnglish(typed) && IsArabic(other);
    }

    static bool IsEnglish(string w)
    {
        w = w.ToLowerInvariant().Trim('.', ',', '!', '?', ';', ':', '"');
        return English.Contains(w) || w.EndsWith("s") && English.Contains(w.Substring(0, w.Length - 1));
    }

    // Accepts common attached prefixes: و / ال / وال / بال / فال / لل.
    static bool IsArabic(string w)
    {
        w = w.Trim('،', '؟', '.', '!');
        if (Arabic.Contains(w)) return true;
        foreach (string p in new[] { "وال", "بال", "فال", "ال", "لل", "و" })
            if (w.StartsWith(p) && w.Length - p.Length >= 2 && Arabic.Contains(w.Substring(p.Length))) return true;
        return false;
    }
}
